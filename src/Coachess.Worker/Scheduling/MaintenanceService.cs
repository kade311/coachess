using Coachess.Model.Enums;
using Coachess.Services.Database;
using Coachess.Services.Database.Entities;
using Coachess.Services.Infrastructure;
using Coachess.Services.Payments;
using Coachess.Services.Recommender;
using Microsoft.EntityFrameworkCore;

namespace Coachess.Worker.Scheduling;

public sealed class MaintenanceService(IServiceScopeFactory scopeFactory, CoachessSettings settings, ILogger<MaintenanceService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private DateTime _lastTraining = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await WaitForDatabaseAsync(stoppingToken);
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await ExpirePendingAsync(stoppingToken);
                await ExpireSubscriptionsAsync(stoppingToken);
                await TrainIfDueAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Maintenance cycle failed; it will be retried in {Interval}", Interval);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task WaitForDatabaseAsync(CancellationToken cancellationToken)
    {
        var delay = TimeSpan.FromSeconds(2);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CoachessDbContext>();
                if (await db.Database.CanConnectAsync(cancellationToken) && await db.Roles.AnyAsync(cancellationToken))
                {
                    logger.LogInformation("Database is ready");
                    return;
                }
            }
            catch (Exception ex)
            {
                logger.LogInformation("Waiting for database: {Message}", ex.Message);
            }

            await Task.Delay(delay, cancellationToken);
            delay = TimeSpan.FromSeconds(Math.Min(30, delay.TotalSeconds * 2));
        }
    }

    private async Task ExpirePendingAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CoachessDbContext>();
        var refunds = scope.ServiceProvider.GetRequiredService<IRefundProcessor>();
        var cutoff = DateTime.UtcNow.AddMinutes(-settings.PendingPaymentTimeoutMinutes);
        const string reason = "Rezervacija nije plaćena u predviđenom roku.";

        var bookings = await db.TrainingBookings.Include(b => b.Payments).Where(b => b.Status == BookingStatus.Pending && b.CreatedAt < cutoff).Take(100).ToListAsync(cancellationToken);
        var enrollments = await db.GroupSessionEnrollments.Include(e => e.Payments).Where(e => e.Status == BookingStatus.Pending && e.CreatedAt < cutoff).Take(100).ToListAsync(cancellationToken);
        var registrations = await db.TournamentRegistrations.Include(r => r.Payments).Where(r => r.Status == BookingStatus.Pending && r.CreatedAt < cutoff).Take(100).ToListAsync(cancellationToken);
        if (bookings.Count + enrollments.Count + registrations.Count == 0)
        {
            return;
        }

        foreach (var booking in bookings)
        {
            await refunds.CancelPendingAsync(booking.Payments);
            Expire(db, AuditEntityType.TrainingBooking, booking.Id, booking.StudentUserId, reason, "Termin oslobođen", $"Rezervacija treninga za {booking.StartsAt:dd.MM.yyyy HH:mm} UTC je otkazana jer nije plaćena.");
            booking.Status = BookingStatus.Cancelled;
            booking.CancelledAt = DateTime.UtcNow;
            booking.CancellationReason = reason;
        }

        foreach (var enrollment in enrollments)
        {
            await refunds.CancelPendingAsync(enrollment.Payments);
            Expire(db, AuditEntityType.GroupEnrollment, enrollment.Id, enrollment.UserId, reason, "Mjesto oslobođeno", "Prijava na grupnu sesiju je otkazana jer nije plaćena.");
            enrollment.Status = BookingStatus.Cancelled;
            enrollment.CancelledAt = DateTime.UtcNow;
            enrollment.CancellationReason = reason;
        }

        foreach (var registration in registrations)
        {
            await refunds.CancelPendingAsync(registration.Payments);
            Expire(db, AuditEntityType.TournamentRegistration, registration.Id, registration.UserId, reason, "Registracija istekla", "Registracija na turnir je otkazana jer kotizacija nije plaćena.");
            registration.Status = BookingStatus.Cancelled;
            registration.CancelledAt = DateTime.UtcNow;
            registration.CancellationReason = reason;
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Expired {Bookings} bookings, {Enrollments} enrollments and {Registrations} registrations", bookings.Count, enrollments.Count, registrations.Count);
    }

    private static void Expire(CoachessDbContext db, AuditEntityType type, int id, int userId, string reason, string title, string message)
    {
        AuditTrail.Record(db, type, id, nameof(BookingStatus.Pending), nameof(BookingStatus.Cancelled), null, reason);
        db.Notifications.Add(new Notification { UserId = userId, Title = title, Message = message, Type = NotificationType.Booking, CreatedAt = DateTime.UtcNow });
    }

    private async Task ExpireSubscriptionsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CoachessDbContext>();
        var now = DateTime.UtcNow;
        var expired = await db.Subscriptions.Where(s => s.Status == SubscriptionStatus.Active && s.EndsAt <= now).Take(100).ToListAsync(cancellationToken);
        foreach (var subscription in expired)
        {
            subscription.Status = SubscriptionStatus.Expired;
            AuditTrail.Record(db, AuditEntityType.Subscription, subscription.Id, nameof(SubscriptionStatus.Active), nameof(SubscriptionStatus.Expired), null, "Istek perioda pretplate");
            db.Notifications.Add(new Notification
            {
                UserId = subscription.UserId, Title = "Premium pretplata je istekla", Message = "Obnovite Coachess Premium da zadržite neograničene zagonetke i video lekcije.",
                Type = NotificationType.Payment, CreatedAt = now
            });
        }

        if (expired.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task TrainIfDueAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CoachessDbContext>();
        var hasActive = await db.RecommenderModels.AnyAsync(m => m.IsActive, cancellationToken);
        var lastTrained = await db.RecommenderModels.MaxAsync(m => (DateTime?)m.TrainedAt, cancellationToken) ?? DateTime.MinValue;
        var due = !hasActive || DateTime.UtcNow - lastTrained >= TimeSpan.FromHours(settings.RecommenderRetrainHours);
        if (!due || DateTime.UtcNow - _lastTraining < TimeSpan.FromMinutes(30))
        {
            return;
        }

        _lastTraining = DateTime.UtcNow;
        var trainer = scope.ServiceProvider.GetRequiredService<IRecommenderTrainer>();
        var outcome = await trainer.TrainAsync(null, true, cancellationToken);
        logger.LogInformation("Scheduled recommender training: {Message}", outcome.Message);
    }
}
