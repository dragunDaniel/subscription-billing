using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;

namespace SubscriptionBilling.Tests;

/// <summary>
/// Makes one payment per key, like the payments API. The real one has its own tests, in its own repository.
/// </summary>
public sealed partial class PaymentsApiStub : HttpMessageHandler
{
    private sealed record Body(long AmountMinor, string Currency, string CardToken);

    private readonly ConcurrentDictionary<string, Payment> _payments = [];

    /// <summary>The payments made, by key.</summary>
    public IReadOnlyDictionary<string, Payment> Payments => _payments;

    /// <summary>The result of the next new payments.</summary>
    public PaymentStatus Result { get; set; } = PaymentStatus.Approved;

    /// <summary>The result of reconciling a pending payment.</summary>
    public PaymentStatus ReconcileResult { get; set; } = PaymentStatus.Approved;
    public bool IsDown { get; set; }

    /// <summary>The payment is made, but the answer never arrives.</summary>
    public bool LosesAnswers { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (IsDown)
        {
            throw new HttpRequestException(HttpRequestError.ConnectionError);
        }

        Assert.Equal(HttpMethod.Post, request.Method);
        var path = request.RequestUri!.AbsolutePath;
        Payment payment;
        if (path == "/payments")
        {
            // The same checks as the real API.
            var key = Assert.Single(request.Headers.GetValues("Idempotency-Key"));
            Assert.Matches(KeyFormat(), key);
            var body = await request.Content!.ReadFromJsonAsync<Body>(token);
            Assert.Equal(new Body(150_000, "ARS", "tok_test"), body);
            payment = _payments.GetOrAdd(key, _ => new Payment(Guid.NewGuid(), Result));
        }
        else
        {
            var (key, pending) = _payments.Single(p => path == $"/payments/{p.Value.Id}/reconcile");
            payment = _payments[key] = pending with { Status = ReconcileResult };
        }

        return LosesAnswers
            ? throw new HttpRequestException(HttpRequestError.ResponseEnded)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { payment.Id, Status = payment.Status.ToString() }),
            };
    }

    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,64}\z")]
    private static partial Regex KeyFormat();
}
