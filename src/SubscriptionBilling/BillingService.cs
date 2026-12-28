using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace SubscriptionBilling;

public class BillingService(
    BillingDbContext db, PaymentsClient payments, TimeProvider clock, ILogger<BillingService> logger)
{
    private static readonly TimeZoneInfo Argentina =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private DateOnly Today =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Argentina).DateTime);

    /// <summary>What to charge today, including what is late because a previous day failed.</summary>
    public async Task<ChargeRequest[]> FindDueAsync()
    {
        var today = Today;
        var due = await db.Subscriptions
            .Where(s => s.Status == SubscriptionStatus.Active && s.NextAttemptOn <= today)
            .Select(s => new ChargeRequest(s.Id, s.Period, s.Attempt))
            .ToArrayAsync();
        logger.LogInformation("{Date:yyyy-MM-dd}: {Count} to charge", today, due.Length);
        return due;
    }

    /// <summary>
    /// Charges one month. If anything fails before the result is saved, the same request can be repeated:
    /// the payments API returns the payment that was already made.
    /// </summary>
    public async Task ChargeAsync(ChargeRequest request)
    {
        var subscription = await db.Subscriptions.SingleAsync(s => s.Id == request.SubscriptionId);
        if (subscription.NextCharge != request)
        {
            logger.LogInformation("{Key}: already done", request.IdempotencyKey);
            return;
        }

        var payment = await payments.PayAsync(request.IdempotencyKey, subscription);
        subscription.Record(payment, Today);
        try
        {
            await db.SaveChangesAsync();
            logger.LogInformation("{Key}: {Result}", request.IdempotencyKey, payment.Status);
        }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2627 })
        {
            // Duplicate primary key: a copy of this message, processed at the same time, saved the result first.
            logger.LogInformation("{Key}: already done", request.IdempotencyKey);
        }
    }
}
