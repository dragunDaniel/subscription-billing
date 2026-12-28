namespace SubscriptionBilling;

/// <summary>The message in the queue: one try to charge one month of a subscription.</summary>
public record ChargeRequest(Guid SubscriptionId, int Period, int Attempt)
{
    /// <summary>
    /// The payments API makes one payment per key. The key does not include the date, so a try that got no
    /// clear answer can be repeated on another day without charging twice.
    /// </summary>
    public string IdempotencyKey => $"{SubscriptionId:N}-{Period}-{Attempt}";
}
