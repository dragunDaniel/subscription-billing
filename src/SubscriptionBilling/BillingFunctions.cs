using Microsoft.Azure.Functions.Worker;

namespace SubscriptionBilling;

public class BillingFunctions(BillingService billing)
{
    private const string Queue = "charges";
    private const string Connection = "ServiceBus";

    /// <summary>
    /// Every day at 9:00 in the time zone of the host. In Azure that is UTC, so it is 6:00 in Argentina.
    /// </summary>
    [Function(nameof(EnqueueDueCharges))]
    [ServiceBusOutput(Queue, Connection = Connection)]
    public Task<ChargeRequest[]> EnqueueDueCharges([TimerTrigger("0 0 9 * * *")] TimerInfo timer) =>
        billing.FindDueAsync();

    /// <summary>If it fails, Service Bus delivers the message again.</summary>
    [Function(nameof(ChargeSubscription))]
    public Task ChargeSubscription([ServiceBusTrigger(Queue, Connection = Connection)] ChargeRequest request) =>
        billing.ChargeAsync(request);
}
