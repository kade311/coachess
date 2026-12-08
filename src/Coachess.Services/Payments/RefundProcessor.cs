using Coachess.Model.Enums;
using Coachess.Model.Exceptions;
using Coachess.Model.Localization;
using Coachess.Services.Database.Entities;
using Coachess.Services.Database;
using Coachess.Services.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Coachess.Services.Payments;

public sealed record RefundStatusChange(Refund Refund, RefundStatus PreviousStatus);

public interface IRefundProcessor
{
    Task<long> RefundRemainingAsync(IEnumerable<Payment> payments, string reason, int? processedByUserId);
    Task<long> RefundAsync(Payment payment, long amountCents, string reason, int? processedByUserId);
    Task<Refund?> RecordExternalRefundAsync(StripeRefundInfo info);
    Task<RefundStatusChange?> UpdateRefundStatusAsync(StripeRefundInfo info);
    Task CancelPendingAsync(IEnumerable<Payment> payments);
    Task<List<Payment>> LoadPaymentsAsync(PaymentPurpose purpose, int referenceId);
}

public sealed class RefundProcessor(CoachessDbContext db, IStripeGateway stripe, CoachessSettings settings) : IRefundProcessor
{
    public const string DashboardRefundReason = "Refund started from the Stripe Dashboard";

    public async Task<long> RefundRemainingAsync(IEnumerable<Payment> payments, string reason, int? processedByUserId)
    {
        long total = 0;
        foreach (var payment in payments.Where(p => p.Status is PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded))
        {
            var remaining = payment.AmountChargedCents - payment.RefundedAmountCents;
            if (remaining > 0)
            {
                total += await RefundAsync(payment, remaining, reason, processedByUserId);
            }
        }

        return total;
    }

    public async Task<long> RefundAsync(Payment payment, long amountCents, string reason, int? processedByUserId)
    {
        if (payment.Status is not (PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded))
        {
            throw new BusinessException(L.T($"Only successfully charged payments can be refunded."));
        }

        var remaining = payment.AmountChargedCents - payment.RefundedAmountCents;
        if (amountCents <= 0 || amountCents > remaining)
        {
            throw new ValidationAppException("AmountCents", L.T($"The refund amount must be between 0.01 and {remaining / 100m:0.00} {payment.Currency.ToUpperInvariant()} (the amount actually charged minus earlier refunds)."));
        }

        var refundNumber = payment.Refunds.Count + 1;
        var result = await stripe.RefundAsync(payment.StripePaymentIntentId, amountCents, payment.Id, $"refund-{payment.Id}-{refundNumber}-{amountCents}");
        var status = MapStatus(result.Status);
        if (status == RefundStatus.Failed)
        {
            throw new PaymentProviderException(L.T($"The payment service rejected the refund."));
        }

        AddRefund(payment, result.Id, amountCents, reason, status, processedByUserId);
        return amountCents;
    }

    public async Task<Refund?> RecordExternalRefundAsync(StripeRefundInfo info)
    {
        if (info.CreatedByCoachess || info.PaymentIntentId is null || await db.Refunds.AnyAsync(r => r.StripeRefundId == info.Id))
        {
            return null;
        }

        var payment = await db.Payments.Include(p => p.Refunds).FirstOrDefaultAsync(p => p.StripePaymentIntentId == info.PaymentIntentId);
        if (payment is null || payment.Status is not (PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded))
        {
            return null;
        }

        var status = MapStatus(info.Status);
        var amount = Math.Min(info.Amount, payment.AmountChargedCents - payment.RefundedAmountCents);
        if (status == RefundStatus.Failed || amount <= 0)
        {
            return null;
        }

        var reason = string.IsNullOrEmpty(info.Reason) ? DashboardRefundReason : $"{DashboardRefundReason} ({info.Reason})";
        return AddRefund(payment, info.Id, amount, reason, status, null);
    }

    public async Task<RefundStatusChange?> UpdateRefundStatusAsync(StripeRefundInfo info)
    {
        var refund = await db.Refunds.Include(r => r.Payment).ThenInclude(p => p.Refunds).FirstOrDefaultAsync(r => r.StripeRefundId == info.Id);
        if (refund is null)
        {
            return null;
        }

        var previous = refund.Status;
        var status = MapStatus(info.Status);
        if (status == previous || previous == RefundStatus.Failed)
        {
            return null;
        }

        refund.Status = status;
        if (status == RefundStatus.Failed)
        {
            var payment = refund.Payment;
            var previousPaymentStatus = payment.Status;
            payment.RefundedAmountCents = Math.Max(0, payment.RefundedAmountCents - refund.AmountCents);
            RecalculateAfterRefund(payment);
            AuditTrail.Record(db, AuditEntityType.Payment, payment.Id, previousPaymentStatus.ToString(), payment.Status.ToString(), null,
                $"Stripe refund {refund.StripeRefundId} failed – the amount was returned to the payment balance");
        }

        return new RefundStatusChange(refund, previous);
    }

    public async Task CancelPendingAsync(IEnumerable<Payment> payments)
    {
        foreach (var payment in payments.Where(p => p.Status == PaymentStatus.Pending))
        {
            await stripe.CancelPaymentIntentAsync(payment.StripePaymentIntentId);
            payment.Status = PaymentStatus.Cancelled;
        }
    }

    public Task<List<Payment>> LoadPaymentsAsync(PaymentPurpose purpose, int referenceId)
    {
        var query = db.Payments.Include(p => p.Refunds).Where(p => p.Purpose == purpose);
        query = purpose switch
        {
            PaymentPurpose.TrainingBooking => query.Where(p => p.TrainingBookingId == referenceId),
            PaymentPurpose.GroupSession => query.Where(p => p.GroupSessionEnrollmentId == referenceId),
            PaymentPurpose.Tournament => query.Where(p => p.TournamentRegistrationId == referenceId),
            _ => query.Where(p => p.SubscriptionId == referenceId)
        };
        return query.ToListAsync();
    }

    private Refund AddRefund(Payment payment, string stripeRefundId, long amountCents, string reason, RefundStatus status, int? processedByUserId)
    {
        var refund = new Refund
        {
            Payment = payment,
            AmountCents = amountCents,
            StripeRefundId = stripeRefundId,
            Reason = reason,
            Status = status,
            ProcessedByUserId = processedByUserId,
            CreatedAt = DateTime.UtcNow
        };
        payment.Refunds.Add(refund);

        var previousStatus = payment.Status;
        payment.RefundedAmountCents += amountCents;
        RecalculateAfterRefund(payment);
        AuditTrail.Record(db, AuditEntityType.Payment, payment.Id, previousStatus.ToString(), payment.Status.ToString(), processedByUserId,
            status == RefundStatus.Pending ? $"{reason} (refund being processed by Stripe)" : reason);
        return refund;
    }

    private void RecalculateAfterRefund(Payment payment)
    {
        var remaining = payment.AmountChargedCents - payment.RefundedAmountCents;
        payment.Status = payment.RefundedAmountCents <= 0 ? PaymentStatus.Succeeded
            : remaining <= 0 ? PaymentStatus.Refunded
            : PaymentStatus.PartiallyRefunded;

        if (payment.CoachProfileId is null || payment.PayoutStatus == PayoutStatus.Paid)
        {
            payment.PlatformFeeCents = payment.CoachProfileId is null ? Math.Max(0, remaining) : payment.PlatformFeeCents;
            return;
        }

        var (fee, payout) = PriceCalculator.Split(Math.Max(0, remaining), settings.PlatformCommissionPercent, true);
        payment.PlatformFeeCents = fee;
        payment.CoachPayoutCents = payout;
        payment.PayoutStatus = payout > 0 ? PayoutStatus.Pending : PayoutStatus.NotApplicable;
    }

    private static RefundStatus MapStatus(string status) => status switch
    {
        "succeeded" => RefundStatus.Succeeded,
        "pending" or "requires_action" => RefundStatus.Pending,
        _ => RefundStatus.Failed
    };
}
