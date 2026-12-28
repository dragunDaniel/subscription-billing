namespace SubscriptionBilling;

public enum SubscriptionStatus
{
    Active,

    /// <summary>Every try for one month failed, so it is not charged any more.</summary>
    Unpaid,
}

/// <summary>A monthly charge to a card.</summary>
/// <param name="amountMinor">In cents, to avoid rounding.</param>
/// <param name="cardToken">A token, never a card number.</param>
/// <param name="startsOn">The day of the first charge.</param>
public class Subscription(string customer, long amountMinor, string currency, string cardToken, DateOnly startsOn)
{
    /// <summary>The first try for a month and three retries, one per day.</summary>
    public const int MaxAttempts = 4;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public string Customer { get; init; } = customer;
    public long AmountMinor { get; init; } = amountMinor;
    public string Currency { get; init; } = currency;
    public string CardToken { get; init; } = cardToken;
    public DateOnly StartsOn { get; init; } = startsOn;
    public SubscriptionStatus Status { get; private set; }

    /// <summary>The month to charge next: 1 is the first one.</summary>
    public int Period { get; private set; } = 1;

    /// <summary>The next try for that month: 1 is the first one.</summary>
    public int Attempt { get; private set; } = 1;
    public DateOnly NextAttemptOn { get; private set; } = startsOn;
    public List<Charge> Charges { get; } = [];

    /// <summary>Null if it is not charged any more.</summary>
    public ChargeRequest? NextCharge =>
        Status == SubscriptionStatus.Active ? new ChargeRequest(Id, Period, Attempt) : null;

    /// <summary>Saves the result of the next charge and decides when to charge again.</summary>
    public void Record(Payment payment, DateOnly today)
    {
        Charges.Add(new Charge
        {
            SubscriptionId = Id,
            Period = Period,
            Attempt = Attempt,
            PaymentId = payment.Id,
            Result = payment.Status,
            Date = today,
        });

        if (payment.IsPaid)
        {
            Period++;
            Attempt = 1;
            // Counted from the first day. Adding a month to the last one would turn the 31st into the 28th for good.
            NextAttemptOn = StartsOn.AddMonths(Period - 1);
        }
        else if (Attempt < MaxAttempts)
        {
            Attempt++;
            NextAttemptOn = today.AddDays(1);
        }
        else
        {
            Status = SubscriptionStatus.Unpaid;
        }
    }
}

/// <summary>The result of one try to charge one month.</summary>
public class Charge
{
    public Guid SubscriptionId { get; init; }
    public int Period { get; init; }
    public int Attempt { get; init; }

    /// <summary>The payment in payment-orchestrator.</summary>
    public Guid PaymentId { get; init; }
    public PaymentStatus Result { get; init; }
    public DateOnly Date { get; init; }
}
