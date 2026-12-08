using Coachess.Model.Exceptions;
using Coachess.Model.Localization;
using Coachess.Services.Infrastructure;
using Microsoft.Extensions.Logging;
using Stripe;

namespace Coachess.Services.Payments;

public record StripeIntent(string Id, string Status, string ClientSecret, long AmountReceived, string Currency);

public record StripeRefundResult(string Id, string Status);

public record StripeRefundInfo(string Id, string? PaymentIntentId, long Amount, string Status, bool CreatedByCoachess, string? Reason);

public record StripeDisputeInfo(string Id, string? PaymentIntentId, long Amount, string? Reason);

public record StripeWebhookEvent(string Type, string? PaymentIntentId, StripeRefundInfo? Refund = null, StripeDisputeInfo? Dispute = null);

public interface IStripeGateway
{
    Task<StripeIntent> CreatePaymentIntentAsync(long amountCents, string description, IDictionary<string, string> metadata, string idempotencyKey);
    Task<StripeIntent> CreateConfirmedSandboxPaymentAsync(long amountCents, string description, string idempotencyKey);
    Task<StripeIntent> GetPaymentIntentAsync(string paymentIntentId);
    Task CancelPaymentIntentAsync(string paymentIntentId);
    Task<StripeRefundResult> RefundAsync(string paymentIntentId, long amountCents, int paymentId, string idempotencyKey);
    StripeWebhookEvent ParseWebhook(string json, string signatureHeader);
}

public sealed class StripeGateway : IStripeGateway
{
    public const string HttpClientName = "Stripe";
    public const string CoachessRefundMetadataKey = "coachess_payment_id";

    private readonly StripeClient _client;
    private readonly CoachessSettings _settings;
    private readonly ILogger<StripeGateway> _logger;

    public StripeGateway(IHttpClientFactory httpClientFactory, CoachessSettings settings, ILogger<StripeGateway> logger)
    {
        _settings = settings;
        _logger = logger;
        _client = new StripeClient(settings.StripeSecretKey, httpClient: new SystemNetHttpClient(httpClientFactory.CreateClient(HttpClientName)));
    }

    public async Task<StripeIntent> CreatePaymentIntentAsync(long amountCents, string description, IDictionary<string, string> metadata, string idempotencyKey)
    {
        try
        {
            var service = new PaymentIntentService(_client);
            var intent = await service.CreateAsync(new PaymentIntentCreateOptions
            {
                Amount = amountCents,
                Currency = _settings.Currency,
                Description = description,
                Metadata = new Dictionary<string, string>(metadata),
                AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true, AllowRedirects = "never" }
            }, new RequestOptions { IdempotencyKey = idempotencyKey });
            return Map(intent);
        }
        catch (StripeException ex)
        {
            _logger.LogError(ex, "Stripe PaymentIntent creation failed");
            throw new PaymentProviderException(L.T($"The payment service is currently unavailable. Please try again in a few minutes."));
        }
    }

    public async Task<StripeIntent> CreateConfirmedSandboxPaymentAsync(long amountCents, string description, string idempotencyKey)
    {
        if (!_settings.StripeSecretKey.StartsWith("sk_test_", StringComparison.Ordinal))
        {
            throw new BusinessException(L.T($"Seed payments are created only in the Stripe sandbox (test) environment."));
        }

        var intent = await new PaymentIntentService(_client).CreateAsync(new PaymentIntentCreateOptions
        {
            Amount = amountCents,
            Currency = _settings.Currency,
            Description = description,
            PaymentMethod = "pm_card_visa",
            Confirm = true,
            AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true, AllowRedirects = "never" }
        }, new RequestOptions { IdempotencyKey = idempotencyKey });
        return Map(intent);
    }

    public async Task<StripeIntent> GetPaymentIntentAsync(string paymentIntentId)
    {
        try
        {
            var intent = await new PaymentIntentService(_client).GetAsync(paymentIntentId);
            return Map(intent);
        }
        catch (StripeException ex)
        {
            _logger.LogError(ex, "Stripe PaymentIntent {Id} retrieval failed", paymentIntentId);
            throw new PaymentProviderException(L.T($"The payment status cannot be checked right now."));
        }
    }

    public async Task CancelPaymentIntentAsync(string paymentIntentId)
    {
        try
        {
            var service = new PaymentIntentService(_client);
            var intent = await service.GetAsync(paymentIntentId);
            if (intent.Status is "requires_payment_method" or "requires_confirmation" or "requires_action")
            {
                await service.CancelAsync(paymentIntentId);
            }
        }
        catch (StripeException ex)
        {
            _logger.LogWarning(ex, "Stripe PaymentIntent {Id} could not be cancelled", paymentIntentId);
        }
    }

    public async Task<StripeRefundResult> RefundAsync(string paymentIntentId, long amountCents, int paymentId, string idempotencyKey)
    {
        try
        {
            var refund = await new RefundService(_client).CreateAsync(new RefundCreateOptions
            {
                PaymentIntent = paymentIntentId,
                Amount = amountCents,
                Metadata = new Dictionary<string, string> { [CoachessRefundMetadataKey] = paymentId.ToString(System.Globalization.CultureInfo.InvariantCulture) }
            }, new RequestOptions { IdempotencyKey = idempotencyKey });
            return new StripeRefundResult(refund.Id, refund.Status);
        }
        catch (StripeException ex)
        {
            _logger.LogError(ex, "Stripe refund for {Id} failed", paymentIntentId);
            throw new PaymentProviderException(L.T($"The payment service could not process the refund: {ex.StripeError?.Message}"));
        }
    }

    public StripeWebhookEvent ParseWebhook(string json, string signatureHeader)
    {
        if (string.IsNullOrEmpty(_settings.StripeWebhookSecret))
        {
            throw new BusinessException(L.T($"The Stripe webhook is not configured."));
        }

        try
        {
            var stripeEvent = EventUtility.ConstructEvent(json, signatureHeader, _settings.StripeWebhookSecret, throwOnApiVersionMismatch: false);
            return stripeEvent.Data.Object switch
            {
                PaymentIntent intent => new StripeWebhookEvent(stripeEvent.Type, intent.Id),
                Stripe.Refund refund => new StripeWebhookEvent(stripeEvent.Type, refund.PaymentIntentId,
                    Refund: new StripeRefundInfo(refund.Id, refund.PaymentIntentId, refund.Amount, refund.Status,
                        refund.Metadata?.ContainsKey(CoachessRefundMetadataKey) == true, refund.Reason)),
                Dispute dispute => new StripeWebhookEvent(stripeEvent.Type, dispute.PaymentIntentId,
                    Dispute: new StripeDisputeInfo(dispute.Id, dispute.PaymentIntentId, dispute.Amount, dispute.Reason)),
                _ => new StripeWebhookEvent(stripeEvent.Type, null)
            };
        }
        catch (StripeException ex)
        {
            _logger.LogWarning(ex, "Invalid Stripe webhook signature");
            throw new UnauthorizedAppException("Invalid webhook signature.");
        }
    }

    private static StripeIntent Map(PaymentIntent intent) =>
        new(intent.Id, intent.Status, intent.ClientSecret, intent.AmountReceived, intent.Currency);
}
