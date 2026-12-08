using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Model.Enums;
using Coachess.Model.Exceptions;
using Coachess.Model.Localization;
using Coachess.Services.Database.Entities;
using Coachess.Services.Database;
using Coachess.Services.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Coachess.Services.Payments;

public interface IPaymentService
{
    PaymentConfigDto GetConfig();
    Task<PaymentIntentDto> CreateAsync(CreatePaymentRequest request);
    Task<PaymentDto> ConfirmAsync(int paymentId);
    Task AbandonAsync(int paymentId);
    Task HandleWebhookAsync(string json, string signature);
    Task<PagedResult<PaymentDto>> GetMineAsync(PaymentSearch search);
    Task<PagedResult<PaymentDto>> SearchAsync(PaymentSearch search);
    Task<PaymentDetailsDto> GetDetailsAsync(int id);
    Task<PaymentDetailsDto> RefundAsync(int id, RefundRequest request);
    Task<PaymentDto> MarkPayoutPaidAsync(int id);
    Task<FinanceSummaryDto> GetSummaryAsync();
    Task<FinanceReportDto> GetReportAsync(DateTime from, DateTime to);
    Task<byte[]> ExportCsvAsync(PaymentSearch search);
}

public sealed class PaymentService(
    CoachessDbContext db,
    IStripeGateway stripe,
    IRefundProcessor refunds,
    ICurrentUserService currentUser,
    IMessagePublisher publisher,
    CoachessSettings settings,
    ILogger<PaymentService> logger) : IPaymentService
{
    private const int CsvMaxRows = 5000;

    public PaymentConfigDto GetConfig() => new() { PublishableKey = settings.StripePublishableKey, Currency = settings.Currency };

    public async Task<PaymentIntentDto> CreateAsync(CreatePaymentRequest request)
    {
        var userId = currentUser.UserId;
        var target = await ResolveTargetAsync(request.Purpose, request.ReferenceId, userId);
        var existing = await refunds.LoadPaymentsAsync(request.Purpose, request.ReferenceId);
        if (existing.Any(p => p.Status is PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded))
        {
            throw new ConflictException(L.T($"This item has already been paid."));
        }

        var pending = existing.FirstOrDefault(p => p.Status == PaymentStatus.Pending);
        if (pending is not null)
        {
            var intent = await stripe.GetPaymentIntentAsync(pending.StripePaymentIntentId);
            if (intent.Status == "succeeded")
            {
                await FinalizeAsync(pending.StripePaymentIntentId);
                throw new ConflictException(L.T($"This item has already been paid."));
            }

            if (intent.Status != "canceled")
            {
                return new PaymentIntentDto { PaymentId = pending.Id, ClientSecret = intent.ClientSecret, AmountCents = pending.AmountCents, Currency = pending.Currency, Description = pending.Description };
            }

            pending.Status = PaymentStatus.Cancelled;
        }

        var created = await stripe.CreatePaymentIntentAsync(target.AmountCents, target.Description,
            new Dictionary<string, string> { ["purpose"] = request.Purpose.ToString(), ["referenceId"] = request.ReferenceId.ToString(CultureInfo.InvariantCulture), ["userId"] = userId.ToString(CultureInfo.InvariantCulture) },
            $"pi-{request.Purpose}-{request.ReferenceId}-{existing.Count + 1}");

        var payment = new Payment
        {
            UserId = userId,
            Purpose = request.Purpose,
            TrainingBookingId = request.Purpose == PaymentPurpose.TrainingBooking ? request.ReferenceId : null,
            GroupSessionEnrollmentId = request.Purpose == PaymentPurpose.GroupSession ? request.ReferenceId : null,
            TournamentRegistrationId = request.Purpose == PaymentPurpose.Tournament ? request.ReferenceId : null,
            SubscriptionId = request.Purpose == PaymentPurpose.Subscription ? request.ReferenceId : null,
            CoachProfileId = target.CoachProfileId,
            Description = target.Description,
            AmountCents = target.AmountCents,
            Currency = settings.Currency,
            StripePaymentIntentId = created.Id,
            Status = PaymentStatus.Pending,
            PayoutStatus = PayoutStatus.NotApplicable,
            CreatedAt = DateTime.UtcNow
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync();
        logger.LogInformation("Payment {PaymentId} created for {Purpose} {ReferenceId}", payment.Id, request.Purpose, request.ReferenceId);
        return new PaymentIntentDto { PaymentId = payment.Id, ClientSecret = created.ClientSecret, AmountCents = payment.AmountCents, Currency = payment.Currency, Description = payment.Description };
    }

    public async Task<PaymentDto> ConfirmAsync(int paymentId)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == paymentId && p.UserId == currentUser.UserId)
                      ?? throw new NotFoundException(L.T($"Payment not found."));
        if (payment.Status == PaymentStatus.Pending)
        {
            var intent = await stripe.GetPaymentIntentAsync(payment.StripePaymentIntentId);
            if (intent.Status == "succeeded")
            {
                await FinalizeAsync(payment.StripePaymentIntentId);
            }
            else if (intent.Status is "requires_payment_method" or "canceled")
            {
                throw new BusinessException(L.T($"The payment was not completed. Check the card details and try again."));
            }
        }

        return await db.Payments.AsNoTracking().Where(p => p.Id == paymentId).Select(ToDto()).SingleAsync();
    }

    public async Task HandleWebhookAsync(string json, string signature)
    {
        var webhook = stripe.ParseWebhook(json, signature);
        logger.LogInformation("Stripe webhook {Type} for {Intent}", webhook.Type, webhook.PaymentIntentId);
        switch (webhook.Type)
        {
            case "payment_intent.succeeded" when webhook.PaymentIntentId is not null:
                await FinalizeAsync(webhook.PaymentIntentId);
                break;
            case "payment_intent.payment_failed" when webhook.PaymentIntentId is not null:
                var failed = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.StripePaymentIntentId == webhook.PaymentIntentId);
                if (failed is not null)
                {
                    await publisher.NotifyAsync(failed.UserId, $"Payment failed", $"The payment for '{failed.Description}' failed. Please try again.", NotificationType.Payment);
                }

                break;
            case "refund.created" when webhook.Refund is not null:
                await HandleExternalRefundAsync(webhook.Refund);
                break;
            case "refund.updated" or "refund.failed" when webhook.Refund is not null:
                await HandleRefundStatusAsync(webhook.Refund);
                break;
            case "charge.dispute.created" when webhook.Dispute is not null:
                await HandleDisputeAsync(webhook.Dispute);
                break;
        }
    }

    private async Task HandleExternalRefundAsync(StripeRefundInfo info)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var refund = await refunds.RecordExternalRefundAsync(info);
        if (refund is null)
        {
            await transaction.RollbackAsync();
            return;
        }

        var payment = refund.Payment;
        if (payment.Status == PaymentStatus.Refunded)
        {
            await CancelTargetAfterFullRefundAsync(payment, refund.Reason, null);
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        logger.LogInformation("Recorded Stripe Dashboard refund {RefundId} for payment {PaymentId}", info.Id, payment.Id);
        await publisher.NotifyAsync(payment.UserId, $"Refund completed",
            $"{refund.AmountCents / 100m:0.00} {payment.Currency.ToUpperInvariant()} for '{payment.Description}' has been refunded to you.", NotificationType.Payment, sendEmail: true);
    }

    private async Task HandleRefundStatusAsync(StripeRefundInfo info)
    {
        var change = await refunds.UpdateRefundStatusAsync(info);
        if (change is null)
        {
            return;
        }

        await db.SaveChangesAsync();
        var payment = change.Refund.Payment;
        logger.LogInformation("Refund {RefundId} changed from {From} to {To}", info.Id, change.PreviousStatus, change.Refund.Status);
        if (change.Refund.Status == RefundStatus.Failed)
        {
            var amount = change.Refund.AmountCents / 100m;
            var currency = payment.Currency.ToUpperInvariant();
            await publisher.NotifyAsync(payment.UserId, $"Refund failed",
                $"The refund of {amount:0.00} {currency} for '{payment.Description}' failed at Stripe. An administrator has been notified.", NotificationType.Payment, sendEmail: true);
            await NotifyAdminsAsync($"Refund failed",
                $"The refund of {amount:0.00} {currency} for '{payment.Description}' failed at Stripe. Transaction #{payment.Id} – check the Stripe Dashboard.");
        }
        else if (change.Refund.Status == RefundStatus.Succeeded)
        {
            await publisher.NotifyAsync(payment.UserId, $"Refund finished",
                $"The refund of {change.Refund.AmountCents / 100m:0.00} {payment.Currency.ToUpperInvariant()} for '{payment.Description}' is complete.", NotificationType.Payment);
        }
    }

    private async Task HandleDisputeAsync(StripeDisputeInfo dispute)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.StripePaymentIntentId == dispute.PaymentIntentId);
        if (payment is not null)
        {
            AuditTrail.Record(db, AuditEntityType.Payment, payment.Id, payment.Status.ToString(), payment.Status.ToString(), null, $"Stripe dispute {dispute.Id} opened ({dispute.Reason})");
            await db.SaveChangesAsync();
        }

        var target = payment is null ? dispute.PaymentIntentId : $"#{payment.Id} '{payment.Description}'";
        await NotifyAdminsAsync($"Dispute opened (chargeback)",
            $"A customer disputed payment {target} for {dispute.Amount / 100m:0.00}. Reason: {dispute.Reason}. Respond in the Stripe Dashboard.");
    }

    private async Task NotifyAdminsAsync(FormattableString title, FormattableString message)
    {
        var adminIds = await db.Users.Where(u => u.IsActive && u.UserRoles.Any(r => r.Role.Name == Roles.Admin)).Select(u => u.Id).ToListAsync();
        foreach (var adminId in adminIds)
        {
            await publisher.NotifyAsync(adminId, title, message, NotificationType.Payment, sendEmail: true);
        }
    }

    private async Task FinalizeAsync(string paymentIntentId)
    {
        var intent = await stripe.GetPaymentIntentAsync(paymentIntentId);
        if (intent.Status != "succeeded")
        {
            return;
        }

        var notifications = new List<(int UserId, FormattableString Title, FormattableString Message)>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var claimed = await db.Payments
            .Where(p => p.StripePaymentIntentId == paymentIntentId && p.Status == PaymentStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PaymentStatus.Succeeded).SetProperty(p => p.PaidAt, DateTime.UtcNow));
        if (claimed == 0)
        {
            await transaction.RollbackAsync();
            return;
        }

        var payment = await db.Payments.Include(p => p.Refunds).SingleAsync(p => p.StripePaymentIntentId == paymentIntentId);
        payment.AmountChargedCents = intent.AmountReceived;
        var (fee, payout) = PriceCalculator.Split(intent.AmountReceived, settings.PlatformCommissionPercent, payment.CoachProfileId.HasValue);
        payment.PlatformFeeCents = fee;
        payment.CoachPayoutCents = payout;
        payment.PayoutStatus = payout > 0 ? PayoutStatus.Pending : PayoutStatus.NotApplicable;
        AuditTrail.Record(db, AuditEntityType.Payment, payment.Id, PaymentStatus.Pending.ToString(), PaymentStatus.Succeeded.ToString(), payment.UserId, "Stripe confirmation");

        var applied = await ApplyEffectsAsync(payment, notifications);
        if (!applied)
        {
            await refunds.RefundRemainingAsync([payment], "Automatic refund: the booking was no longer active when the payment arrived.", null);
            notifications.Add((payment.UserId, $"Payment refunded", $"The booking '{payment.Description}' expired before the payment was confirmed, so the amount was refunded automatically."));
        }
        else
        {
            notifications.Add((payment.UserId, $"Payment successful", $"Your payment of {payment.AmountChargedCents / 100m:0.00} {payment.Currency.ToUpperInvariant()} for '{payment.Description}' is confirmed."));
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        logger.LogInformation("Payment {PaymentId} finalized (effects applied: {Applied})", payment.Id, applied);
        foreach (var n in notifications)
        {
            await publisher.NotifyAsync(n.UserId, n.Title, n.Message, NotificationType.Payment, sendEmail: n.UserId == payment.UserId);
        }
    }

    private async Task<bool> ApplyEffectsAsync(Payment payment, List<(int, FormattableString, FormattableString)> notifications)
    {
        switch (payment.Purpose)
        {
            case PaymentPurpose.TrainingBooking:
            {
                var booking = await db.TrainingBookings.Include(b => b.CoachProfile).SingleAsync(b => b.Id == payment.TrainingBookingId);
                if (booking.Status != BookingStatus.Pending)
                {
                    return false;
                }

                booking.Status = BookingStatus.Confirmed;
                booking.ConfirmedAt = DateTime.UtcNow;
                AuditTrail.Record(db, AuditEntityType.TrainingBooking, booking.Id, nameof(BookingStatus.Pending), nameof(BookingStatus.Confirmed), payment.UserId, "Payment confirmed");
                notifications.Add((booking.CoachProfile.UserId, $"New confirmed session", $"A training session was booked for {booking.StartsAt:dd.MM.yyyy HH:mm} UTC."));
                return true;
            }
            case PaymentPurpose.GroupSession:
            {
                var enrollment = await db.GroupSessionEnrollments.Include(e => e.GroupSession).ThenInclude(g => g.CoachProfile).SingleAsync(e => e.Id == payment.GroupSessionEnrollmentId);
                if (enrollment.Status != BookingStatus.Pending || enrollment.GroupSession.Status != GroupSessionStatus.Scheduled)
                {
                    return false;
                }

                enrollment.Status = BookingStatus.Confirmed;
                enrollment.ConfirmedAt = DateTime.UtcNow;
                AuditTrail.Record(db, AuditEntityType.GroupEnrollment, enrollment.Id, nameof(BookingStatus.Pending), nameof(BookingStatus.Confirmed), payment.UserId, "Payment confirmed");
                notifications.Add((enrollment.GroupSession.CoachProfile.UserId, $"New group session participant", $"A new participant confirmed a seat in '{enrollment.GroupSession.Title}'."));
                return true;
            }
            case PaymentPurpose.Tournament:
            {
                var registration = await db.TournamentRegistrations.Include(r => r.Tournament).SingleAsync(r => r.Id == payment.TournamentRegistrationId);
                if (registration.Status != BookingStatus.Pending || registration.Tournament.Status != TournamentStatus.Open)
                {
                    return false;
                }

                registration.Status = BookingStatus.Confirmed;
                registration.ConfirmedAt = DateTime.UtcNow;
                AuditTrail.Record(db, AuditEntityType.TournamentRegistration, registration.Id, nameof(BookingStatus.Pending), nameof(BookingStatus.Confirmed), payment.UserId, "Entry fee paid");
                return true;
            }
            default:
            {
                var subscription = await db.Subscriptions.Include(s => s.SubscriptionPlan).SingleAsync(s => s.Id == payment.SubscriptionId);
                if (subscription.Status != SubscriptionStatus.Pending)
                {
                    return false;
                }

                var now = DateTime.UtcNow;
                var currentEnd = await db.Subscriptions
                    .Where(s => s.UserId == subscription.UserId && s.Status == SubscriptionStatus.Active && s.EndsAt > now)
                    .MaxAsync(s => (DateTime?)s.EndsAt);
                subscription.StartsAt = currentEnd ?? now;
                subscription.EndsAt = subscription.SubscriptionPlan.Interval == SubscriptionInterval.Yearly
                    ? subscription.StartsAt.Value.AddYears(1)
                    : subscription.StartsAt.Value.AddMonths(1);
                subscription.Status = SubscriptionStatus.Active;
                AuditTrail.Record(db, AuditEntityType.Subscription, subscription.Id, nameof(SubscriptionStatus.Pending), nameof(SubscriptionStatus.Active), payment.UserId, "Subscription paid");
                return true;
            }
        }
    }

    public async Task<PagedResult<PaymentDto>> GetMineAsync(PaymentSearch search)
    {
        search.UserId = currentUser.UserId;
        var query = Filter(search).Where(p => p.Status != PaymentStatus.Cancelled);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(p => p.CreatedAt).Skip(search.Skip).Take(search.PageSize).Select(ToDto()).ToListAsync();
        return new PagedResult<PaymentDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task AbandonAsync(int paymentId)
    {
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Id == paymentId && p.UserId == currentUser.UserId)
                      ?? throw new NotFoundException(L.T($"Payment not found."));
        if (payment.Status != PaymentStatus.Pending)
        {
            return;
        }

        var intent = await stripe.GetPaymentIntentAsync(payment.StripePaymentIntentId);
        if (intent.Status is "succeeded" or "processing")
        {
            // The customer did pay after all - keep the payment and let confirmation/webhook finish it.
            if (intent.Status == "succeeded")
            {
                await FinalizeAsync(payment.StripePaymentIntentId);
            }

            return;
        }

        await stripe.CancelPaymentIntentAsync(payment.StripePaymentIntentId);
        payment.Status = PaymentStatus.Cancelled;
        AuditTrail.Record(db, AuditEntityType.Payment, payment.Id, nameof(PaymentStatus.Pending), nameof(PaymentStatus.Cancelled), payment.UserId,
            "Checkout abandoned by the user");

        if (payment.Purpose == PaymentPurpose.Subscription && payment.SubscriptionId is { } subscriptionId)
        {
            var subscription = await db.Subscriptions.FirstOrDefaultAsync(s => s.Id == subscriptionId && s.Status == SubscriptionStatus.Pending);
            if (subscription is not null)
            {
                subscription.Status = SubscriptionStatus.Cancelled;
                subscription.CancelledAt = DateTime.UtcNow;
            }
        }

        await db.SaveChangesAsync();
        logger.LogInformation("Payment {PaymentId} abandoned at checkout and cancelled", payment.Id);
    }

    public async Task<PagedResult<PaymentDto>> SearchAsync(PaymentSearch search)
    {
        var query = Filter(search);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(p => p.CreatedAt).Skip(search.Skip).Take(search.PageSize).Select(ToDto()).ToListAsync();
        return new PagedResult<PaymentDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<PaymentDetailsDto> GetDetailsAsync(int id)
    {
        var dto = await db.Payments.AsNoTracking().Where(p => p.Id == id).Select(ToDto()).FirstOrDefaultAsync()
                  ?? throw new NotFoundException(L.T($"Transaction not found."));
        var refundRows = await db.Refunds.AsNoTracking().Where(r => r.PaymentId == id).OrderByDescending(r => r.CreatedAt)
            .Select(r => new RefundDto
            {
                Id = r.Id, AmountCents = r.AmountCents, Reason = r.Reason, Status = r.Status, CreatedAt = r.CreatedAt,
                ProcessedByName = r.ProcessedByUser != null ? r.ProcessedByUser.FirstName + " " + r.ProcessedByUser.LastName : "Sistem"
            }).ToListAsync();
        return new PaymentDetailsDto
        {
            Id = dto.Id, StripePaymentIntentId = dto.StripePaymentIntentId, UserId = dto.UserId, UserName = dto.UserName, Purpose = dto.Purpose,
            Description = dto.Description, AmountCents = dto.AmountCents, AmountChargedCents = dto.AmountChargedCents, RefundedAmountCents = dto.RefundedAmountCents,
            PlatformFeeCents = dto.PlatformFeeCents, CoachPayoutCents = dto.CoachPayoutCents, CoachName = dto.CoachName, PayoutStatus = dto.PayoutStatus,
            Currency = dto.Currency, Status = dto.Status, IsPaid = dto.IsPaid, CreatedAt = dto.CreatedAt, PaidAt = dto.PaidAt, CanRefund = dto.CanRefund,
            Refunds = refundRows
        };
    }

    public async Task<PaymentDetailsDto> RefundAsync(int id, RefundRequest request)
    {
        var payment = await db.Payments.Include(p => p.Refunds).FirstOrDefaultAsync(p => p.Id == id)
                      ?? throw new NotFoundException(L.T($"Transaction not found."));
        var amount = request.AmountCents ?? payment.AmountChargedCents - payment.RefundedAmountCents;
        await using var transaction = await db.Database.BeginTransactionAsync();
        await refunds.RefundAsync(payment, amount, request.Reason, currentUser.UserId);
        if (payment.Status == PaymentStatus.Refunded)
        {
            await CancelTargetAfterFullRefundAsync(payment, request.Reason, currentUser.UserId);
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        var pending = payment.Refunds.OrderByDescending(r => r.Id).First().Status == RefundStatus.Pending;
        var refunded = amount / 100m;
        var currency = payment.Currency.ToUpperInvariant();
        if (pending)
        {
            await publisher.NotifyAsync(payment.UserId, $"Refund started",
                $"A refund of {refunded:0.00} {currency} for '{payment.Description}' has been started. Reason: {request.Reason}", NotificationType.Payment, sendEmail: true);
        }
        else
        {
            await publisher.NotifyAsync(payment.UserId, $"Refund completed",
                $"{refunded:0.00} {currency} for '{payment.Description}' has been refunded to you. Reason: {request.Reason}", NotificationType.Payment, sendEmail: true);
        }
        return await GetDetailsAsync(id);
    }

    private async Task CancelTargetAfterFullRefundAsync(Payment payment, string reason, int? userId)
    {
        var now = DateTime.UtcNow;
        if (payment.TrainingBookingId is { } bookingId)
        {
            var booking = await db.TrainingBookings.SingleAsync(b => b.Id == bookingId);
            if (BookingStateMachine.CanTransition(booking.Status, BookingStatus.Cancelled))
            {
                AuditTrail.Record(db, AuditEntityType.TrainingBooking, booking.Id, booking.Status.ToString(), nameof(BookingStatus.Cancelled), userId, reason);
                booking.Status = BookingStatus.Cancelled;
                booking.CancelledAt = now;
                booking.CancelledByUserId = userId;
                booking.CancellationReason = reason;
            }
        }
        else if (payment.GroupSessionEnrollmentId is { } enrollmentId)
        {
            var enrollment = await db.GroupSessionEnrollments.SingleAsync(e => e.Id == enrollmentId);
            if (BookingStateMachine.CanTransition(enrollment.Status, BookingStatus.Cancelled))
            {
                AuditTrail.Record(db, AuditEntityType.GroupEnrollment, enrollment.Id, enrollment.Status.ToString(), nameof(BookingStatus.Cancelled), userId, reason);
                enrollment.Status = BookingStatus.Cancelled;
                enrollment.CancelledAt = now;
                enrollment.CancelledByUserId = userId;
                enrollment.CancellationReason = reason;
            }
        }
        else if (payment.TournamentRegistrationId is { } registrationId)
        {
            var registration = await db.TournamentRegistrations.SingleAsync(r => r.Id == registrationId);
            if (BookingStateMachine.CanTransition(registration.Status, BookingStatus.Cancelled))
            {
                AuditTrail.Record(db, AuditEntityType.TournamentRegistration, registration.Id, registration.Status.ToString(), nameof(BookingStatus.Cancelled), userId, reason);
                registration.Status = BookingStatus.Cancelled;
                registration.CancelledAt = now;
                registration.CancelledByUserId = userId;
                registration.CancellationReason = reason;
            }
        }
        else if (payment.SubscriptionId is { } subscriptionId)
        {
            var subscription = await db.Subscriptions.SingleAsync(s => s.Id == subscriptionId);
            AuditTrail.Record(db, AuditEntityType.Subscription, subscription.Id, subscription.Status.ToString(), nameof(SubscriptionStatus.Cancelled), userId, reason);
            subscription.Status = SubscriptionStatus.Cancelled;
            subscription.CancelledAt = now;
        }
    }

    public async Task<PaymentDto> MarkPayoutPaidAsync(int id)
    {
        var updated = await db.Payments.Where(p => p.Id == id && p.PayoutStatus == PayoutStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.PayoutStatus, PayoutStatus.Paid));
        if (updated == 0)
        {
            throw new BusinessException(L.T($"The payout for this transaction is not pending."));
        }

        var payment = await db.Payments.AsNoTracking().Where(p => p.Id == id).Select(ToDto()).SingleAsync();
        var coachUserId = await db.Payments.Where(p => p.Id == id).Select(p => p.CoachProfile!.UserId).SingleAsync();
        await publisher.NotifyAsync(coachUserId, $"Payout completed", $"You have been paid {payment.CoachPayoutCents / 100m:0.00} {payment.Currency.ToUpperInvariant()} for '{payment.Description}'.", NotificationType.Payment);
        return payment;
    }

    public async Task<FinanceSummaryDto> GetSummaryAsync()
    {
        var since = DateTime.UtcNow.AddDays(-30);
        var stats = await db.Payments.AsNoTracking()
            .Where(p => p.PaidAt != null && p.PaidAt >= since)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Gross = g.Sum(p => p.AmountChargedCents),
                Refunded = g.Sum(p => p.RefundedAmountCents),
                Fee = g.Sum(p => p.PlatformFeeCents),
                Count = g.Count()
            }).FirstOrDefaultAsync();
        var pendingPayouts = await db.Payments.Where(p => p.PayoutStatus == PayoutStatus.Pending).SumAsync(p => (long?)p.CoachPayoutCents) ?? 0;
        return new FinanceSummaryDto
        {
            GrossLast30DaysCents = stats?.Gross ?? 0,
            RefundedLast30DaysCents = stats?.Refunded ?? 0,
            NetCommissionLast30DaysCents = stats?.Fee ?? 0,
            TransactionsLast30Days = stats?.Count ?? 0,
            PendingPayoutsCents = pendingPayouts
        };
    }

    public async Task<FinanceReportDto> GetReportAsync(DateTime from, DateTime to)
    {
        if (to < from)
        {
            throw new ValidationAppException("to", L.T($"The 'to' date must be after the 'from' date."));
        }

        var end = to.Date.AddDays(1);
        var paid = db.Payments.AsNoTracking().Where(p => p.PaidAt != null && p.PaidAt >= from.Date && p.PaidAt < end);
        var byPurpose = await paid.GroupBy(p => p.Purpose).Select(g => new FinanceByPurposeDto
        {
            Purpose = g.Key,
            Count = g.Count(),
            GrossCents = g.Sum(p => p.AmountChargedCents),
            RefundedCents = g.Sum(p => p.RefundedAmountCents),
            PlatformFeeCents = g.Sum(p => p.PlatformFeeCents)
        }).ToListAsync();
        var byCoach = await paid.Where(p => p.CoachProfileId != null)
            .GroupBy(p => new { p.CoachProfile!.User.FirstName, p.CoachProfile.User.LastName })
            .Select(g => new FinanceByCoachDto
            {
                CoachName = g.Key.FirstName + " " + g.Key.LastName,
                Sessions = g.Count(),
                PayoutCents = g.Sum(p => p.CoachPayoutCents),
                PendingPayoutCents = g.Where(p => p.PayoutStatus == PayoutStatus.Pending).Sum(p => p.CoachPayoutCents)
            }).OrderByDescending(x => x.PayoutCents).Take(Paging.MaxPageSize).ToListAsync();
        return new FinanceReportDto
        {
            From = from.Date,
            To = to.Date,
            GeneratedAt = DateTime.UtcNow,
            GrossCents = byPurpose.Sum(x => x.GrossCents),
            RefundedCents = byPurpose.Sum(x => x.RefundedCents),
            PlatformFeeCents = byPurpose.Sum(x => x.PlatformFeeCents),
            CoachPayoutCents = byCoach.Sum(x => x.PayoutCents),
            ByPurpose = byPurpose,
            ByCoach = byCoach
        };
    }

    public async Task<byte[]> ExportCsvAsync(PaymentSearch search)
    {
        var rows = await Filter(search).OrderByDescending(p => p.CreatedAt).Take(CsvMaxRows).Select(ToDto()).ToListAsync();
        var sb = new StringBuilder();
        sb.AppendLine("Id;StripeId;Korisnik;Tip;Opis;Iznos;Naplaceno;Refundirano;Provizija;IsplataTreneru;StatusIsplate;Status;Kreirano;Placeno");
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(';',
                r.Id, r.StripePaymentIntentId, Csv(r.UserName), r.Purpose, Csv(r.Description),
                Money(r.AmountCents), Money(r.AmountChargedCents), Money(r.RefundedAmountCents), Money(r.PlatformFeeCents), Money(r.CoachPayoutCents),
                r.PayoutStatus, r.Status, r.CreatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                r.PaidAt?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
        }

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private IQueryable<Payment> Filter(PaymentSearch search)
    {
        var query = db.Payments.AsNoTracking();
        if (search.UserId.HasValue)
        {
            query = query.Where(p => p.UserId == search.UserId);
        }

        if (search.Purpose.HasValue)
        {
            query = query.Where(p => p.Purpose == search.Purpose);
        }

        if (search.Status.HasValue)
        {
            query = query.Where(p => p.Status == search.Status);
        }

        if (search.From.HasValue)
        {
            query = query.Where(p => p.CreatedAt >= search.From.Value.Date);
        }

        if (search.To.HasValue)
        {
            var end = search.To.Value.Date.AddDays(1);
            query = query.Where(p => p.CreatedAt < end);
        }

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            var term = search.Search.Trim();
            query = query.Where(p => p.StripePaymentIntentId.Contains(term) || p.Description.Contains(term)
                                     || (p.User.FirstName + " " + p.User.LastName).Contains(term) || p.User.Username.Contains(term));
        }

        return query;
    }

    private static Expression<Func<Payment, PaymentDto>> ToDto() => p => new PaymentDto
    {
        Id = p.Id,
        StripePaymentIntentId = p.StripePaymentIntentId,
        UserId = p.UserId,
        UserName = p.User.FirstName + " " + p.User.LastName,
        Purpose = p.Purpose,
        Description = p.Description,
        AmountCents = p.AmountCents,
        AmountChargedCents = p.AmountChargedCents,
        RefundedAmountCents = p.RefundedAmountCents,
        PlatformFeeCents = p.PlatformFeeCents,
        CoachPayoutCents = p.CoachPayoutCents,
        CoachName = p.CoachProfile != null ? p.CoachProfile.User.FirstName + " " + p.CoachProfile.User.LastName : null,
        PayoutStatus = p.PayoutStatus,
        Currency = p.Currency,
        Status = p.Status,
        IsPaid = p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded,
        CreatedAt = p.CreatedAt,
        PaidAt = p.PaidAt,
        CanRefund = (p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded) && p.AmountChargedCents > p.RefundedAmountCents
            ? new ActionAvailability { Allowed = true }
            : new ActionAvailability
            {
                Allowed = false,
                Reason = p.Status == PaymentStatus.Refunded ? L.Text("The amount has already been fully refunded.")
                    : p.Status == PaymentStatus.Pending ? L.Text("The payment has not been charged yet.")
                    : L.Text("Only successful payments can be refunded.")
            }
    };

    private async Task<(long AmountCents, string Description, int? CoachProfileId)> ResolveTargetAsync(PaymentPurpose purpose, int referenceId, int userId)
    {
        switch (purpose)
        {
            case PaymentPurpose.TrainingBooking:
            {
                var b = await db.TrainingBookings.AsNoTracking().Where(x => x.Id == referenceId && x.StudentUserId == userId)
                            .Select(x => new { x.Status, x.PriceCents, x.StartsAt, x.CoachProfileId, Coach = x.CoachProfile.User.FirstName + " " + x.CoachProfile.User.LastName })
                            .FirstOrDefaultAsync() ?? throw new NotFoundException(L.T($"Booking not found."));
                EnsurePending(b.Status);
                if (b.StartsAt <= DateTime.UtcNow)
                {
                    throw new BusinessException(L.T($"This slot has passed and can no longer be paid."));
                }

                return (b.PriceCents, $"Private training – {b.Coach} ({b.StartsAt:dd.MM.yyyy HH:mm} UTC)", b.CoachProfileId);
            }
            case PaymentPurpose.GroupSession:
            {
                var e = await db.GroupSessionEnrollments.AsNoTracking().Where(x => x.Id == referenceId && x.UserId == userId)
                            .Select(x => new { x.Status, x.PriceCents, x.GroupSession.Title, x.GroupSession.CoachProfileId })
                            .FirstOrDefaultAsync() ?? throw new NotFoundException(L.T($"Group session registration not found."));
                EnsurePending(e.Status);
                return (e.PriceCents, $"Group session – {e.Title}", e.CoachProfileId);
            }
            case PaymentPurpose.Tournament:
            {
                var r = await db.TournamentRegistrations.AsNoTracking().Where(x => x.Id == referenceId && x.UserId == userId)
                            .Select(x => new { x.Status, x.PriceCents, x.Tournament.Name })
                            .FirstOrDefaultAsync() ?? throw new NotFoundException(L.T($"Tournament registration not found."));
                EnsurePending(r.Status);
                return (r.PriceCents, $"Entry fee – {r.Name}", null);
            }
            case PaymentPurpose.Subscription:
            {
                var s = await db.Subscriptions.AsNoTracking().Where(x => x.Id == referenceId && x.UserId == userId)
                            .Select(x => new { x.Status, x.PriceCents, x.SubscriptionPlan.Name })
                            .FirstOrDefaultAsync() ?? throw new NotFoundException(L.T($"Subscription not found."));
                if (s.Status != SubscriptionStatus.Pending)
                {
                    throw new ConflictException(L.T($"The subscription is already active or cancelled."));
                }

                return (s.PriceCents, $"Coachess Premium – {s.Name}", null);
            }
            default:
                throw new BusinessException(L.T($"Unknown payment purpose."));
        }
    }

    private static void EnsurePending(BookingStatus status)
    {
        if (status != BookingStatus.Pending)
        {
            throw new ConflictException(status == BookingStatus.Confirmed ? L.T($"This item has already been paid.") : L.T($"The booking is not active and cannot be paid."));
        }
    }

    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    private static string Money(long cents) => (cents / 100m).ToString("0.00", CultureInfo.InvariantCulture);
}
