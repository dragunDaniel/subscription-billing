using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SubscriptionBilling;

public enum PaymentStatus
{
    /// <summary>The API does not know yet whether the card was charged.</summary>
    Pending,
    Approved,
    Declined,
    Failed,
    RefundPending,
    Refunded,
}

public record Payment(Guid Id, PaymentStatus Status)
{
    /// <summary>A refund does not change this: charging that month again would undo it.</summary>
    public bool IsPaid => Status is PaymentStatus.Approved or PaymentStatus.RefundPending or PaymentStatus.Refunded;
}

/// <summary>Calls payment-orchestrator.</summary>
public class PaymentsClient(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Makes a payment, or returns the one already made with the same key. It throws if the API does not
    /// answer or does not know the result yet: then the same call has to be repeated later.
    /// </summary>
    public async Task<Payment> PayAsync(string idempotencyKey, Subscription subscription)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "payments")
        {
            Headers = { { "Idempotency-Key", idempotencyKey } },
            Content = JsonContent.Create(
                new { subscription.AmountMinor, subscription.Currency, subscription.CardToken }),
        };
        var payment = await SendAsync(request);
        if (payment.Status == PaymentStatus.Pending)
        {
            using var reconcile = new HttpRequestMessage(HttpMethod.Post, $"payments/{payment.Id}/reconcile");
            payment = await SendAsync(reconcile);
        }

        return payment.Status != PaymentStatus.Pending
            ? payment
            : throw new InvalidOperationException($"Payment {payment.Id} has no result yet.");
    }

    private async Task<Payment> SendAsync(HttpRequestMessage request)
    {
        using var response = await http.SendAsync(request);
        return await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Payment>(Json)
            ?? throw new JsonException("Empty answer.");
    }
}
