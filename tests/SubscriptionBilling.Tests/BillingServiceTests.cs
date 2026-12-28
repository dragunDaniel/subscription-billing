using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace SubscriptionBilling.Tests;

public sealed class BillingServiceTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly DateOnly Start = new(2027, 1, 10);

    private readonly PaymentsApiStub _api = new();
    private readonly TestClock _clock = new();
    private readonly Subscription _subscription = new("Ana", 150_000, "ARS", "tok_test", Start);

    public async ValueTask InitializeAsync()
    {
        await using var db = sqlServer.NewDbContext();
        await db.Subscriptions.ExecuteDeleteAsync();
        db.Subscriptions.Add(_subscription);
        await db.SaveChangesAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Running_twice_on_the_same_day_charges_once()
    {
        SetDay(Start);

        // The second run happens before the messages of the first one are processed.
        ChargeRequest[] messages = [.. await FindDueAsync(), .. await FindDueAsync()];
        Assert.Equal(2, messages.Length);
        foreach (var message in messages)
        {
            await ChargeAsync(message);
        }

        // And the third one, after.
        Assert.Empty(await FindDueAsync());
        await AssertPaidOnceAsync();
    }

    [Fact]
    public async Task The_same_message_processed_twice_at_once_charges_once()
    {
        SetDay(Start);
        var message = Assert.Single(await FindDueAsync());

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ChargeAsync(message)));

        await AssertPaidOnceAsync();
    }

    [Fact]
    public async Task A_card_that_never_works_is_tried_on_four_days_and_no_more()
    {
        _api.Result = PaymentStatus.Declined;

        for (var day = 0; day < 40; day++)
        {
            await RunDayAsync(Start.AddDays(day));
        }

        var subscription = await LoadAsync();
        Assert.Equal(SubscriptionStatus.Unpaid, subscription.Status);
        Assert.Equal(
            [Start, Start.AddDays(1), Start.AddDays(2), Start.AddDays(3)],
            subscription.Charges.OrderBy(c => c.Attempt).Select(c => c.Date));
        Assert.Equal(4, _api.Payments.Count);
    }

    [Fact]
    public async Task A_card_that_works_again_is_charged_once()
    {
        _api.Result = PaymentStatus.Declined;
        await RunDayAsync(Start);
        _api.Result = PaymentStatus.Approved;
        await RunDayAsync(Start.AddDays(1));
        await RunDayAsync(Start.AddDays(2));

        var subscription = await LoadAsync();
        Assert.Equal(
            [PaymentStatus.Declined, PaymentStatus.Approved],
            subscription.Charges.OrderBy(c => c.Attempt).Select(c => c.Result));
        Assert.Equal(Start.AddMonths(1), subscription.NextAttemptOn);
    }

    [Fact]
    public async Task Is_charged_once_a_month()
    {
        for (var day = Start.AddDays(-5); day < Start.AddMonths(2); day = day.AddDays(1))
        {
            await RunDayAsync(day);
        }

        var subscription = await LoadAsync();
        Assert.Equal([Start, Start.AddMonths(1)], subscription.Charges.OrderBy(c => c.Period).Select(c => c.Date));
        Assert.Equal(2, _api.Payments.Count);
    }

    [Fact]
    public async Task A_day_without_running_is_charged_on_the_next_one()
    {
        await RunDayAsync(Start.AddDays(3));

        await AssertPaidOnceAsync();
    }

    [Fact]
    public async Task The_day_starts_at_midnight_in_Argentina()
    {
        _clock.Now = new DateTimeOffset(2027, 1, 10, 2, 59, 59, TimeSpan.Zero);
        Assert.Empty(await FindDueAsync());

        _clock.Now = new DateTimeOffset(2027, 1, 10, 3, 0, 0, TimeSpan.Zero);
        Assert.Single(await FindDueAsync());
    }

    [Fact]
    public async Task A_charge_whose_answer_is_lost_is_not_made_again()
    {
        _api.LosesAnswers = true;
        await Assert.ThrowsAsync<HttpRequestException>(() => RunDayAsync(Start));
        Assert.Empty((await LoadAsync()).Charges);

        _api.LosesAnswers = false;
        await RunDayAsync(Start.AddDays(1));

        await AssertPaidOnceAsync();
    }

    [Fact]
    public async Task A_day_with_the_API_down_does_not_count_as_a_failed_try()
    {
        _api.IsDown = true;
        await Assert.ThrowsAsync<HttpRequestException>(() => RunDayAsync(Start));

        _api.IsDown = false;
        await RunDayAsync(Start.AddDays(1));

        await AssertPaidOnceAsync();
    }

    [Fact]
    public async Task A_pending_payment_is_reconciled()
    {
        _api.Result = PaymentStatus.Pending;

        await RunDayAsync(Start);

        await AssertPaidOnceAsync();
    }

    [Fact]
    public async Task A_payment_that_stays_pending_is_not_made_again()
    {
        _api.Result = PaymentStatus.Pending;
        _api.ReconcileResult = PaymentStatus.Pending;
        await Assert.ThrowsAsync<InvalidOperationException>(() => RunDayAsync(Start));
        Assert.Empty((await LoadAsync()).Charges);

        _api.ReconcileResult = PaymentStatus.Approved;
        await RunDayAsync(Start.AddDays(1));

        await AssertPaidOnceAsync();
    }

    private void SetDay(DateOnly day) => _clock.Now = new DateTimeOffset(day, new TimeOnly(9, 0), TimeSpan.Zero);

    /// <summary>What the two functions do on one day.</summary>
    private async Task RunDayAsync(DateOnly day)
    {
        SetDay(day);
        foreach (var message in await FindDueAsync())
        {
            await ChargeAsync(message);
        }
    }

    private async Task<ChargeRequest[]> FindDueAsync()
    {
        await using var db = sqlServer.NewDbContext();
        return await NewService(db).FindDueAsync();
    }

    private async Task ChargeAsync(ChargeRequest message)
    {
        await using var db = sqlServer.NewDbContext();
        await NewService(db).ChargeAsync(message);
    }

    private BillingService NewService(BillingDbContext db)
    {
        var http = new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("http://payments/") };
        return new BillingService(db, new PaymentsClient(http), _clock, NullLogger<BillingService>.Instance);
    }

    private async Task<Subscription> LoadAsync()
    {
        await using var db = sqlServer.NewDbContext();
        return await db.Subscriptions.Include(s => s.Charges).SingleAsync();
    }

    private async Task AssertPaidOnceAsync()
    {
        var payment = Assert.Single(_api.Payments).Value;
        var subscription = await LoadAsync();
        var charge = Assert.Single(subscription.Charges);
        Assert.Equal((1, 1, payment.Id, PaymentStatus.Approved), (charge.Period, charge.Attempt, charge.PaymentId, charge.Result));
        Assert.Equal((2, Start.AddMonths(1)), (subscription.Period, subscription.NextAttemptOn));
    }
}
