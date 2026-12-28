namespace SubscriptionBilling.Tests;

public class SubscriptionTests
{
    private static readonly DateOnly Start = new(2027, 1, 31);

    private readonly Subscription _subscription = new("Ana", 150_000, "ARS", "tok_test", Start);

    [Fact]
    public void Starts_with_the_first_month()
    {
        Assert.Equal(new ChargeRequest(_subscription.Id, 1, 1), _subscription.NextCharge);
        Assert.Equal(Start, _subscription.NextAttemptOn);
    }

    [Fact]
    public void Is_charged_on_the_same_day_of_each_month_or_on_the_last_one()
    {
        var days = new List<DateOnly>();
        for (var month = 0; month < 4; month++)
        {
            Record(PaymentStatus.Approved, _subscription.NextAttemptOn);
            days.Add(_subscription.NextAttemptOn);
        }

        Assert.Equal([new(2027, 2, 28), new(2027, 3, 31), new(2027, 4, 30), new(2027, 5, 31)], days);
        Assert.Equal(new ChargeRequest(_subscription.Id, 5, 1), _subscription.NextCharge);
    }

    [Theory]
    [InlineData(PaymentStatus.Declined)]
    [InlineData(PaymentStatus.Failed)]
    public void A_failed_charge_is_tried_again_the_next_day(PaymentStatus result)
    {
        Record(result, Start);

        Assert.Equal(new ChargeRequest(_subscription.Id, 1, 2), _subscription.NextCharge);
        Assert.Equal(Start.AddDays(1), _subscription.NextAttemptOn);
    }

    [Fact]
    public void After_the_last_try_it_is_not_charged_any_more()
    {
        for (var day = 0; day < Subscription.MaxAttempts; day++)
        {
            Assert.Equal(SubscriptionStatus.Active, _subscription.Status);
            Record(PaymentStatus.Declined, Start.AddDays(day));
        }

        Assert.Equal(SubscriptionStatus.Unpaid, _subscription.Status);
        Assert.Null(_subscription.NextCharge);
        Assert.Equal([1, 2, 3, 4], _subscription.Charges.Select(c => c.Attempt));
    }

    [Fact]
    public void Paying_on_a_retry_does_not_move_the_next_month()
    {
        Record(PaymentStatus.Declined, Start);
        Record(PaymentStatus.Declined, Start.AddDays(1));
        Record(PaymentStatus.Approved, Start.AddDays(2));

        Assert.Equal(new ChargeRequest(_subscription.Id, 2, 1), _subscription.NextCharge);
        Assert.Equal(new DateOnly(2027, 2, 28), _subscription.NextAttemptOn);
    }

    [Theory]
    [InlineData(PaymentStatus.RefundPending)]
    [InlineData(PaymentStatus.Refunded)]
    public void A_refunded_month_is_not_charged_again(PaymentStatus result)
    {
        Record(result, Start);

        Assert.Equal(2, _subscription.Period);
    }

    private void Record(PaymentStatus result, DateOnly today) =>
        _subscription.Record(new Payment(Guid.NewGuid(), result), today);
}
