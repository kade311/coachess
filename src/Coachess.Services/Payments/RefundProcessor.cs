using Coachess.Model.Enums;
using Coachess.Model.Exceptions;
using Coachess.Services.Database;
using Coachess.Services.Database.Entities;
using Coachess.Services.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Coachess.Services.Payments;

public interface IRefundProcessor
{
    Task<long> RefundRemainingAsync(IEnumerable<Payment> payments, string reason, int? processedByUserId);
    Task<long> RefundAsync(Payment payment, long amountCents, string reason, int? processedByUserId);
    Task CancelPendingAsync(IEnumerable<Payment> payments);
    Task<List<Payment>> LoadPaymentsAsync(PaymentPurpose purpose, int referenceId);
}

public sealed class RefundProcessor(CoachessDbContext db, IStripeGateway stripe) : IRefundProcessor
{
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
            throw new BusinessException("Refundirati se mogu samo uspješno naplaćene uplate.");
        }

        var remaining = payment.AmountChargedCents - payment.RefundedAmountCents;
        if (amountCents <= 0 || amountCents > remaining)
        {
            throw new ValidationAppException("AmountCents", $"Iznos refundacije mora biti između 0,01 i {remaining / 100m:0.00} {payment.Currency.ToUpperInvariant()} (stvarno naplaćeni iznos umanjen za prethodne povrate).");
        }

        var refundNumber = payment.Refunds.Count + 1;
        var result = await stripe.RefundAsync(payment.StripePaymentIntentId, amountCents, $"refund-{payment.Id}-{refundNumber}-{amountCents}");
        var refund = new Refund
        {
            Payment = payment,
            AmountCents = amountCents,
            StripeRefundId = result.Id,
            Reason = reason,
            Status = result.Status is "succeeded" or "pending" ? RefundStatus.Succeeded : RefundStatus.Failed,
            ProcessedByUserId = processedByUserId,
            CreatedAt = DateTime.UtcNow
        };
        payment.Refunds.Add(refund);
        if (refund.Status == RefundStatus.Failed)
        {
            throw new PaymentProviderException("Platni servis je odbio refundaciju.");
        }

        var previousStatus = payment.Status;
        payment.RefundedAmountCents += amountCents;
        payment.Status = payment.RefundedAmountCents >= payment.AmountChargedCents ? PaymentStatus.Refunded : PaymentStatus.PartiallyRefunded;
        if (payment.PayoutStatus == PayoutStatus.Pending && payment.AmountChargedCents > 0)
        {
            var remainingShare = (decimal)(payment.AmountChargedCents - payment.RefundedAmountCents) / payment.AmountChargedCents;
            var originalPayout = payment.CoachPayoutCents;
            payment.CoachPayoutCents = (long)Math.Round(originalPayout * remainingShare, MidpointRounding.AwayFromZero);
            payment.PlatformFeeCents = payment.AmountChargedCents - payment.RefundedAmountCents - payment.CoachPayoutCents;
            if (payment.CoachPayoutCents == 0)
            {
                payment.PayoutStatus = PayoutStatus.NotApplicable;
            }
        }

        AuditTrail.Record(db, AuditEntityType.Payment, payment.Id, previousStatus.ToString(), payment.Status.ToString(), processedByUserId, reason);
        return amountCents;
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
}
