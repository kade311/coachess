using System.Linq.Expressions;
using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Model.Enums;
using Coachess.Model.Exceptions;
using Coachess.Model.Localization;
using Coachess.Services.Database.Entities;
using Coachess.Services.Database;
using Coachess.Services.Infrastructure;
using Coachess.Services.Payments;
using Microsoft.EntityFrameworkCore;

namespace Coachess.Services.Services;

public interface ITournamentService
{
    Task<PagedResult<TournamentDto>> SearchAsync(TournamentSearch search);
    Task<TournamentDto> GetAsync(int id);
    Task<TournamentDto> CreateAsync(TournamentUpsertRequest request);
    Task<TournamentDto> UpdateAsync(int id, TournamentUpsertRequest request);
    Task<TournamentDto> ChangeStatusAsync(int id, ChangeTournamentStatusRequest request);
    Task DeleteAsync(int id);
    Task<TournamentDto> RegisterAsync(int id);
    Task<TournamentDto> CancelRegistrationAsync(int registrationId, string? reason);
    Task<PagedResult<TournamentRegistrationDto>> GetRegistrationsAsync(int id, BaseSearch search);
    Task<TournamentReportDto> GetReportAsync(DateTime from, DateTime to);
}

public sealed class TournamentService(
    CoachessDbContext db,
    ICurrentUserService currentUser,
    IRefundProcessor refunds,
    IMessagePublisher publisher) : ITournamentService
{
    public async Task<PagedResult<TournamentDto>> SearchAsync(TournamentSearch search)
    {
        var userId = currentUser.UserId;
        var query = db.Tournaments.AsNoTracking();
        if (!currentUser.IsAdmin)
        {
            query = query.Where(t => t.Status != TournamentStatus.Draft);
        }

        if (search.Status.HasValue)
        {
            query = query.Where(t => t.Status == search.Status);
        }

        if (search.CompletedOnly)
        {
            query = query.Where(t => t.Status == TournamentStatus.Completed);
        }

        if (search.MineOnly)
        {
            query = query.Where(t => t.Registrations.Any(r => r.UserId == userId && r.Status != BookingStatus.Cancelled));
        }

        if (search.From.HasValue)
        {
            query = query.Where(t => t.StartsAt >= search.From.Value.Date);
        }

        if (search.To.HasValue)
        {
            var end = search.To.Value.Date.AddDays(1);
            query = query.Where(t => t.StartsAt < end);
        }

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(t => t.Name.Contains(search.Search) || t.TournamentFormat.Name.Contains(search.Search));
        }

        var total = await query.CountAsync();
        var rows = await query.OrderBy(t => t.Status == TournamentStatus.Completed || t.Status == TournamentStatus.Cancelled).ThenBy(t => t.StartsAt)
            .Skip(search.Skip).Take(search.PageSize).Select(Row(userId)).ToListAsync();
        var isPremium = await Premium.IsPremiumAsync(db, userId);
        return new PagedResult<TournamentDto> { Items = rows.Select(r => Map(r, isPremium)).ToList(), TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<TournamentDto> GetAsync(int id)
    {
        var userId = currentUser.UserId;
        var row = await db.Tournaments.AsNoTracking().Where(t => t.Id == id && (t.Status != TournamentStatus.Draft || currentUser.IsAdmin))
                      .Select(Row(userId)).FirstOrDefaultAsync()
                  ?? throw new NotFoundException(L.T($"Tournament not found."));
        return Map(row, await Premium.IsPremiumAsync(db, userId));
    }

    public async Task<TournamentDto> CreateAsync(TournamentUpsertRequest request)
    {
        var tournament = new Tournament { Status = TournamentStatus.Draft, CreatedByUserId = currentUser.UserId, CreatedAt = DateTime.UtcNow };
        await ApplyAsync(tournament, request, 0);
        db.Tournaments.Add(tournament);
        await db.SaveChangesAsync();
        return await GetAsync(tournament.Id);
    }

    public async Task<TournamentDto> UpdateAsync(int id, TournamentUpsertRequest request)
    {
        var tournament = await db.Tournaments.FirstOrDefaultAsync(t => t.Id == id) ?? throw new NotFoundException(L.T($"Tournament not found."));
        if (tournament.Status is TournamentStatus.Completed or TournamentStatus.Cancelled)
        {
            throw new BusinessException(L.T($"A completed or cancelled tournament cannot be edited."));
        }

        var registered = await db.TournamentRegistrations.CountAsync(r => r.TournamentId == id && (r.Status == BookingStatus.Pending || r.Status == BookingStatus.Confirmed));
        if (registered > 0 && request.EntryFeeCents != tournament.EntryFeeCents)
        {
            throw new ValidationAppException(nameof(request.EntryFeeCents), L.T($"The entry fee cannot be changed after players have registered."));
        }

        await ApplyAsync(tournament, request, registered);
        await db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task<TournamentDto> ChangeStatusAsync(int id, ChangeTournamentStatusRequest request)
    {
        var tournament = await db.Tournaments.FirstOrDefaultAsync(t => t.Id == id) ?? throw new NotFoundException(L.T($"Tournament not found."));
        TournamentStateMachine.EnsureTransition(tournament.Status, request.Status);
        if (request.Status == TournamentStatus.Cancelled && string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new ValidationAppException(nameof(request.Reason), L.T($"A cancellation reason is required and will be sent to all registered players."));
        }

        var registrations = await db.TournamentRegistrations.Include(r => r.Payments).ThenInclude(p => p.Refunds)
            .Where(r => r.TournamentId == id && (r.Status == BookingStatus.Pending || r.Status == BookingStatus.Confirmed)).ToListAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (request.Status == TournamentStatus.Cancelled)
        {
            foreach (var registration in registrations)
            {
                await refunds.CancelPendingAsync(registration.Payments);
                await refunds.RefundRemainingAsync(registration.Payments, "Tournament cancelled: " + request.Reason, currentUser.UserId);
                AuditTrail.Record(db, AuditEntityType.TournamentRegistration, registration.Id, registration.Status.ToString(), nameof(BookingStatus.Cancelled), currentUser.UserId, request.Reason);
                registration.Status = BookingStatus.Cancelled;
                registration.CancelledAt = DateTime.UtcNow;
                registration.CancelledByUserId = currentUser.UserId;
                registration.CancellationReason = request.Reason;
            }
        }
        else if (request.Status == TournamentStatus.Completed)
        {
            foreach (var registration in registrations.Where(r => r.Status == BookingStatus.Confirmed))
            {
                AuditTrail.Record(db, AuditEntityType.TournamentRegistration, registration.Id, registration.Status.ToString(), nameof(BookingStatus.Completed), currentUser.UserId, "Tournament completed");
                registration.Status = BookingStatus.Completed;
            }
        }
        else if (request.Status == TournamentStatus.InProgress)
        {
            foreach (var registration in registrations.Where(r => r.Status == BookingStatus.Pending))
            {
                await refunds.CancelPendingAsync(registration.Payments);
                AuditTrail.Record(db, AuditEntityType.TournamentRegistration, registration.Id, registration.Status.ToString(), nameof(BookingStatus.Cancelled), currentUser.UserId, "The entry fee was not paid before the tournament started");
                registration.Status = BookingStatus.Cancelled;
                registration.CancelledAt = DateTime.UtcNow;
                registration.CancellationReason = "The entry fee was not paid before the tournament started";
            }
        }

        AuditTrail.Record(db, AuditEntityType.Tournament, id, tournament.Status.ToString(), request.Status.ToString(), currentUser.UserId, request.Reason);
        tournament.Status = request.Status;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        foreach (var registration in registrations)
        {
            FormattableString message = request.Status switch
            {
                TournamentStatus.Cancelled => $"The tournament '{tournament.Name}' was cancelled. Reason: {request.Reason}. The paid entry fee is being refunded.",
                TournamentStatus.InProgress => $"The tournament '{tournament.Name}' has started. Good luck!",
                TournamentStatus.Completed => $"The tournament '{tournament.Name}' is over. Thank you for taking part!",
                _ => $"The tournament '{tournament.Name}' changed its status."
            };
            await publisher.NotifyAsync(registration.UserId, $"Tournament status changed", message, NotificationType.Tournament, sendEmail: request.Status == TournamentStatus.Cancelled);
        }

        return await GetAsync(id);
    }

    public async Task DeleteAsync(int id)
    {
        var tournament = await db.Tournaments.FirstOrDefaultAsync(t => t.Id == id) ?? throw new NotFoundException(L.T($"Tournament not found."));
        if (tournament.Status != TournamentStatus.Draft || await db.TournamentRegistrations.AnyAsync(r => r.TournamentId == id))
        {
            throw new ConflictException(L.T($"Only draft tournaments without registrations can be deleted. Cancel published tournaments instead."));
        }

        db.Tournaments.Remove(tournament);
        await db.SaveChangesAsync();
    }

    public async Task<TournamentDto> RegisterAsync(int id)
    {
        var userId = currentUser.UserId;
        var isPremium = await Premium.IsPremiumAsync(db, userId);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var row = await db.Tournaments.AsNoTracking().Where(t => t.Id == id).Select(Row(userId)).FirstOrDefaultAsync()
                  ?? throw new NotFoundException(L.T($"Tournament not found."));
        var availability = CanRegister(row, isPremium);
        if (!availability.Allowed)
        {
            throw new BusinessException(availability.Reason!);
        }

        var price = row.IsPremiumFreeEntry && isPremium ? 0 : row.EntryFeeCents;
        var registration = new TournamentRegistration
        {
            TournamentId = id,
            UserId = userId,
            PriceCents = price,
            Status = price == 0 ? BookingStatus.Confirmed : BookingStatus.Pending,
            ConfirmedAt = price == 0 ? DateTime.UtcNow : null,
            CreatedAt = DateTime.UtcNow
        };
        db.TournamentRegistrations.Add(registration);
        await db.SaveChangesAsync();
        AuditTrail.Record(db, AuditEntityType.TournamentRegistration, registration.Id, null, registration.Status.ToString(), userId,
            price == 0 ? (row.EntryFeeCents > 0 ? "Free entry with Premium" : "Free tournament") : "Registration created, waiting for the entry fee");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await publisher.NotifyAsync(userId, $"Tournament registration",
            price == 0 ? $"You are registered for the tournament '{row.Name}'." : (FormattableString)$"Your place in the tournament '{row.Name}' is reserved. Confirm it by paying the entry fee.", NotificationType.Tournament);
        return await GetAsync(id);
    }

    public async Task<TournamentDto> CancelRegistrationAsync(int registrationId, string? reason)
    {
        var registration = await db.TournamentRegistrations.Include(r => r.Tournament)
                               .FirstOrDefaultAsync(r => r.Id == registrationId && (r.UserId == currentUser.UserId || currentUser.IsAdmin))
                           ?? throw new NotFoundException(L.T($"Registration not found."));
        BookingStateMachine.EnsureTransition(registration.Status, BookingStatus.Cancelled);
        var byAdmin = currentUser.IsAdmin && registration.UserId != currentUser.UserId;
        if (byAdmin && string.IsNullOrWhiteSpace(reason))
        {
            throw new ValidationAppException("Reason", L.T($"A reason for rejecting the registration is required."));
        }

        if (!byAdmin && (registration.Tournament.Status != TournamentStatus.Open || registration.Tournament.RegistrationDeadline < DateTime.UtcNow))
        {
            throw new BusinessException(L.T($"A registration can be cancelled only until the registration deadline."));
        }

        var finalReason = string.IsNullOrWhiteSpace(reason) ? "Cancelled by the player" : reason.Trim();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var payments = await refunds.LoadPaymentsAsync(PaymentPurpose.Tournament, registration.Id);
        await refunds.CancelPendingAsync(payments);
        await refunds.RefundRemainingAsync(payments, "Registration cancelled: " + finalReason, currentUser.UserId);
        AuditTrail.Record(db, AuditEntityType.TournamentRegistration, registration.Id, registration.Status.ToString(), nameof(BookingStatus.Cancelled), currentUser.UserId, finalReason);
        registration.Status = BookingStatus.Cancelled;
        registration.CancelledAt = DateTime.UtcNow;
        registration.CancelledByUserId = currentUser.UserId;
        registration.CancellationReason = finalReason;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        if (byAdmin)
        {
            await publisher.NotifyAsync(registration.UserId, $"Registration rejected",
                $"Your registration for '{registration.Tournament.Name}' was cancelled. Reason: {finalReason}.", NotificationType.Tournament, sendEmail: true);
        }

        return await GetAsync(registration.TournamentId);
    }

    public async Task<PagedResult<TournamentRegistrationDto>> GetRegistrationsAsync(int id, BaseSearch search)
    {
        var onlineSince = DateTime.UtcNow - Projections.OnlineWindow;
        var query = db.TournamentRegistrations.AsNoTracking().Where(r => r.TournamentId == id);
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(r => r.User.Username.Contains(search.Search) || (r.User.FirstName + " " + r.User.LastName).Contains(search.Search));
        }

        var total = await query.CountAsync();
        var items = await query.OrderBy(r => r.Status).ThenByDescending(r => r.User.Rating).Skip(search.Skip).Take(search.PageSize)
            .Select(r => new TournamentRegistrationDto
            {
                Id = r.Id,
                Status = r.Status,
                CreatedAt = r.CreatedAt,
                IsPaid = r.Payments.Any(p => p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded),
                Player = new PublicUserDto
                {
                    Id = r.User.Id, Username = r.User.Username, FullName = r.User.FirstName + " " + r.User.LastName, Rating = r.User.Rating,
                    ProfileImageId = r.User.ProfileImageId, CountryName = r.User.Country != null ? r.User.Country.Name : null, IsOnline = r.User.LastSeenAt >= onlineSince
                }
            }).ToListAsync();
        return new PagedResult<TournamentRegistrationDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<TournamentReportDto> GetReportAsync(DateTime from, DateTime to)
    {
        if (to < from)
        {
            throw new ValidationAppException("to", L.T($"The 'to' date must be after the 'from' date."));
        }

        var end = to.Date.AddDays(1);
        var rows = await db.Tournaments.AsNoTracking().Where(t => t.StartsAt >= from.Date && t.StartsAt < end && t.Status != TournamentStatus.Draft)
            .OrderBy(t => t.StartsAt).Take(500)
            .Select(t => new TournamentReportRowDto
            {
                Name = t.Name,
                FormatName = t.TournamentFormat.Name,
                TimeControlName = t.TimeControl.Name,
                StartsAt = t.StartsAt,
                Status = t.Status,
                ConfirmedPlayers = t.Registrations.Count(r => r.Status == BookingStatus.Confirmed || r.Status == BookingStatus.Completed),
                MaxPlayers = t.MaxPlayers,
                EntryFeeCents = t.EntryFeeCents,
                RevenueCents = t.Registrations.SelectMany(r => r.Payments).Where(p => p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded || p.Status == PaymentStatus.Refunded)
                    .Sum(p => (long?)(p.AmountChargedCents - p.RefundedAmountCents)) ?? 0,
                PrizeFundCents = t.PrizeFundCents
            }).ToListAsync();
        return new TournamentReportDto
        {
            From = from.Date,
            To = to.Date,
            GeneratedAt = DateTime.UtcNow,
            TournamentCount = rows.Count,
            TotalPlayers = rows.Sum(r => r.ConfirmedPlayers),
            TotalRevenueCents = rows.Sum(r => r.RevenueCents),
            TotalPrizeFundCents = rows.Sum(r => r.PrizeFundCents),
            Rows = rows
        };
    }

    private async Task ApplyAsync(Tournament tournament, TournamentUpsertRequest request, int registered)
    {
        if (!await db.TournamentFormats.AnyAsync(f => f.Id == request.TournamentFormatId))
        {
            throw new ValidationAppException(nameof(request.TournamentFormatId), L.T($"The selected format does not exist."));
        }

        if (!await db.TimeControls.AnyAsync(t => t.Id == request.TimeControlId))
        {
            throw new ValidationAppException(nameof(request.TimeControlId), L.T($"The selected time control does not exist."));
        }

        var startsAt = DateTime.SpecifyKind(request.StartsAt, DateTimeKind.Utc);
        var deadline = DateTime.SpecifyKind(request.RegistrationDeadline, DateTimeKind.Utc);
        if (tournament.Id == 0 && startsAt <= DateTime.UtcNow)
        {
            throw new ValidationAppException(nameof(request.StartsAt), L.T($"The start date must be in the future."));
        }

        if (deadline > startsAt)
        {
            throw new ValidationAppException(nameof(request.RegistrationDeadline), L.T($"The registration deadline must be before the tournament starts."));
        }

        if (request.MaxPlayers < registered)
        {
            throw new ValidationAppException(nameof(request.MaxPlayers), L.T($"The maximum number of players cannot be lower than the number of registered players ({registered})."));
        }

        if (request.ImageFileId.HasValue && !await db.StoredFiles.AnyAsync(f => f.Id == request.ImageFileId && f.Category == FileCategory.TournamentImage))
        {
            throw new ValidationAppException(nameof(request.ImageFileId), L.T($"Image not found."));
        }

        tournament.Name = request.Name.Trim();
        tournament.Description = request.Description?.Trim();
        tournament.TournamentFormatId = request.TournamentFormatId;
        tournament.TimeControlId = request.TimeControlId;
        tournament.Rounds = request.Rounds;
        tournament.MaxPlayers = request.MaxPlayers;
        tournament.EntryFeeCents = request.EntryFeeCents;
        tournament.PrizeFundCents = request.PrizeFundCents;
        tournament.StartsAt = startsAt;
        tournament.RegistrationDeadline = deadline;
        tournament.IsPremiumFreeEntry = request.IsPremiumFreeEntry;
        tournament.ImageFileId = request.ImageFileId ?? tournament.ImageFileId;
    }

    private sealed class TournamentRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = null!;
        public string? Description { get; init; }
        public int TournamentFormatId { get; init; }
        public string FormatName { get; init; } = null!;
        public int TimeControlId { get; init; }
        public string TimeControlName { get; init; } = null!;
        public int Rounds { get; init; }
        public int MaxPlayers { get; init; }
        public int Registered { get; init; }
        public int Paying { get; init; }
        public long EntryFeeCents { get; init; }
        public long PrizeFundCents { get; init; }
        public DateTime StartsAt { get; init; }
        public DateTime RegistrationDeadline { get; init; }
        public TournamentStatus Status { get; init; }
        public bool IsPremiumFreeEntry { get; init; }
        public int? ImageFileId { get; init; }
        public BookingStatus? MyStatus { get; init; }
        public int? MyRegistrationId { get; init; }
        public bool IsPaid { get; init; }
    }

    private static Expression<Func<Tournament, TournamentRow>> Row(int userId) => t => new TournamentRow
    {
        Id = t.Id,
        Name = t.Name,
        Description = t.Description,
        TournamentFormatId = t.TournamentFormatId,
        FormatName = t.TournamentFormat.Name,
        TimeControlId = t.TimeControlId,
        TimeControlName = t.TimeControl.Name,
        Rounds = t.Rounds,
        MaxPlayers = t.MaxPlayers,
        Registered = t.Registrations.Count(r => r.Status == BookingStatus.Pending || r.Status == BookingStatus.Confirmed || r.Status == BookingStatus.Completed),
        Paying = t.Registrations.Count(r => (r.Status == BookingStatus.Pending || r.Status == BookingStatus.Confirmed || r.Status == BookingStatus.Completed) && r.PriceCents > 0),
        EntryFeeCents = t.EntryFeeCents,
        PrizeFundCents = t.PrizeFundCents,
        StartsAt = t.StartsAt,
        RegistrationDeadline = t.RegistrationDeadline,
        Status = t.Status,
        IsPremiumFreeEntry = t.IsPremiumFreeEntry,
        ImageFileId = t.ImageFileId,
        MyStatus = t.Registrations.Where(r => r.UserId == userId).OrderByDescending(r => r.CreatedAt).Select(r => (BookingStatus?)r.Status).FirstOrDefault(),
        MyRegistrationId = t.Registrations.Where(r => r.UserId == userId).OrderByDescending(r => r.CreatedAt).Select(r => (int?)r.Id).FirstOrDefault(),
        IsPaid = t.Registrations.Where(r => r.UserId == userId).SelectMany(r => r.Payments).Any(p => p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded)
    };

    private static ActionAvailability CanRegister(TournamentRow t, bool isPremium)
    {
        if (t.Status != TournamentStatus.Open)
        {
            return ActionAvailability.No(L.T($"Registrations for this tournament are not open."));
        }

        if (t.RegistrationDeadline < DateTime.UtcNow)
        {
            return ActionAvailability.No(L.T($"The registration deadline has passed."));
        }

        if (t.MyStatus is BookingStatus.Pending or BookingStatus.Confirmed or BookingStatus.Completed)
        {
            return ActionAvailability.No(t.MyStatus == BookingStatus.Pending ? L.T($"You have already reserved a place – confirm it with a payment.") : L.T($"You are already registered."));
        }

        return t.Registered >= t.MaxPlayers ? ActionAvailability.No(L.T($"The tournament is full.")) : ActionAvailability.Yes();
    }

    private static TournamentDto Map(TournamentRow t, bool isPremium) => new()
    {
        Id = t.Id, Name = t.Name, Description = t.Description, TournamentFormatId = t.TournamentFormatId, FormatName = t.FormatName, TimeControlId = t.TimeControlId,
        TimeControlName = t.TimeControlName, Rounds = t.Rounds, MaxPlayers = t.MaxPlayers, RegisteredPlayers = t.Registered, FreeSpots = Math.Max(0, t.MaxPlayers - t.Registered),
        EntryFeeCents = t.IsPremiumFreeEntry && isPremium ? 0 : t.EntryFeeCents, PrizeFundCents = t.PrizeFundCents, EstimatedRevenueCents = t.Paying * t.EntryFeeCents,
        StartsAt = t.StartsAt, RegistrationDeadline = t.RegistrationDeadline, Status = t.Status, IsPremiumFreeEntry = t.IsPremiumFreeEntry, ImageFileId = t.ImageFileId,
        MyRegistrationStatus = t.MyStatus, MyRegistrationId = t.MyRegistrationId, IsPaid = t.IsPaid, CanRegister = CanRegister(t, isPremium)
    };
}

public interface ISubscriptionService
{
    Task<SubscriptionDto?> GetCurrentAsync();
    Task<PagedResult<SubscriptionDto>> GetHistoryAsync(BaseSearch search);
    Task<SubscriptionDto> SubscribeAsync(CreateSubscriptionRequest request);
    Task<SubscriptionDto> CancelPendingAsync(int id);
}

public sealed class SubscriptionService(CoachessDbContext db, ICurrentUserService currentUser, IRefundProcessor refunds) : ISubscriptionService
{
    public async Task<SubscriptionDto?> GetCurrentAsync()
    {
        var now = DateTime.UtcNow;
        return await db.Subscriptions.AsNoTracking().Where(s => s.UserId == currentUser.UserId && s.Status == SubscriptionStatus.Active && s.EndsAt > now)
            .OrderByDescending(s => s.EndsAt).Select(ToDto).FirstOrDefaultAsync();
    }

    public async Task<PagedResult<SubscriptionDto>> GetHistoryAsync(BaseSearch search)
    {
        var query = db.Subscriptions.AsNoTracking().Where(s => s.UserId == currentUser.UserId);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(s => s.CreatedAt).Skip(search.Skip).Take(search.PageSize).Select(ToDto).ToListAsync();
        return new PagedResult<SubscriptionDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<SubscriptionDto> SubscribeAsync(CreateSubscriptionRequest request)
    {
        var userId = currentUser.UserId;
        var plan = await db.SubscriptionPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.SubscriptionPlanId && p.IsActive)
                   ?? throw new ValidationAppException(nameof(request.SubscriptionPlanId), L.T($"The selected plan does not exist or is not active."));
        var pending = await db.Subscriptions.FirstOrDefaultAsync(s => s.UserId == userId && s.Status == SubscriptionStatus.Pending);
        if (pending is not null && pending.SubscriptionPlanId == plan.Id)
        {
            return await db.Subscriptions.AsNoTracking().Where(s => s.Id == pending.Id).Select(ToDto).SingleAsync();
        }

        if (pending is not null)
        {
            await refunds.CancelPendingAsync(await refunds.LoadPaymentsAsync(PaymentPurpose.Subscription, pending.Id));
            pending.Status = SubscriptionStatus.Cancelled;
            pending.CancelledAt = DateTime.UtcNow;
        }

        var subscription = new Subscription { UserId = userId, SubscriptionPlanId = plan.Id, PriceCents = plan.PriceCents, Status = SubscriptionStatus.Pending, CreatedAt = DateTime.UtcNow };
        db.Subscriptions.Add(subscription);
        await db.SaveChangesAsync();
        return await db.Subscriptions.AsNoTracking().Where(s => s.Id == subscription.Id).Select(ToDto).SingleAsync();
    }

    public async Task<SubscriptionDto> CancelPendingAsync(int id)
    {
        var subscription = await db.Subscriptions.FirstOrDefaultAsync(s => s.Id == id && s.UserId == currentUser.UserId)
                           ?? throw new NotFoundException(L.T($"Subscription not found."));
        if (subscription.Status != SubscriptionStatus.Pending)
        {
            throw new BusinessException(L.T($"Only an unpaid subscription can be cancelled. Contact support for a refund of an active subscription."));
        }

        await refunds.CancelPendingAsync(await refunds.LoadPaymentsAsync(PaymentPurpose.Subscription, id));
        subscription.Status = SubscriptionStatus.Cancelled;
        subscription.CancelledAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await db.Subscriptions.AsNoTracking().Where(s => s.Id == id).Select(ToDto).SingleAsync();
    }

    private static readonly Expression<Func<Subscription, SubscriptionDto>> ToDto = s => new SubscriptionDto
    {
        Id = s.Id,
        PlanName = s.SubscriptionPlan.Name,
        Interval = s.SubscriptionPlan.Interval,
        PriceCents = s.PriceCents,
        Status = s.Status,
        StartsAt = s.StartsAt,
        EndsAt = s.EndsAt,
        IsPaid = s.Payments.Any(p => p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded)
    };
}

public interface IDashboardService
{
    Task<DashboardDto> GetAsync(int months);
    Task<ContentStatsDto> GetContentStatsAsync();
}

public sealed class DashboardService(CoachessDbContext db) : IDashboardService
{
    public async Task<DashboardDto> GetAsync(int months)
    {
        months = Math.Clamp(months, 1, 24);
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var from = monthStart.AddMonths(-(months - 1));
        var activeSince = now.AddDays(-30);

        var activeUsers = await db.Users.CountAsync(u => u.IsActive && u.LastSeenAt >= activeSince);
        var coaches = await db.CoachProfiles.CountAsync(c => c.VerificationStatus == VerificationStatus.Approved);
        var pending = await db.CoachProfiles.CountAsync(c => c.VerificationStatus == VerificationStatus.Pending);
        var revenue = await db.Payments.Where(p => p.PaidAt >= monthStart).SumAsync(p => (long?)(p.AmountChargedCents - p.RefundedAmountCents)) ?? 0;
        var tournaments = await db.Tournaments.CountAsync(t => t.Status == TournamentStatus.Open || t.Status == TournamentStatus.InProgress);

        var users = await db.Users.Where(u => u.CreatedAt >= from).GroupBy(u => new { u.CreatedAt.Year, u.CreatedAt.Month }).Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() }).ToListAsync();
        var attempts = await db.PuzzleAttempts.Where(a => a.CreatedAt >= from).GroupBy(a => new { a.CreatedAt.Year, a.CreatedAt.Month }).Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() }).ToListAsync();
        var games = await db.Games.Where(g => g.StartedAt >= from).GroupBy(g => new { g.StartedAt.Year, g.StartedAt.Month }).Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() }).ToListAsync();
        var money = await db.Payments.Where(p => p.PaidAt >= from).GroupBy(p => new { p.PaidAt!.Value.Year, p.PaidAt.Value.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Sum = g.Sum(p => p.AmountChargedCents - p.RefundedAmountCents) }).ToListAsync();
        var activity = Enumerable.Range(0, months).Select(i => from.AddMonths(i)).Select(m => new ActivityPointDto
        {
            Period = m.ToString("MM/yyyy"),
            NewUsers = users.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month)?.Count ?? 0,
            PuzzleAttempts = attempts.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month)?.Count ?? 0,
            GamesPlayed = games.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month)?.Count ?? 0,
            RevenueCents = money.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month)?.Sum ?? 0
        }).ToList();

        var pendingCoaches = await db.CoachProfiles.AsNoTracking().Where(c => c.VerificationStatus == VerificationStatus.Pending).OrderBy(c => c.SubmittedAt).Take(5)
            .Select(c => new CoachVerificationListItemDto
            {
                Id = c.Id, FullName = c.User.FirstName + " " + c.User.LastName, FideTitleCode = c.FideTitle != null ? c.FideTitle.Code : null,
                FideRating = c.FideRating, Status = c.VerificationStatus, SubmittedAt = c.SubmittedAt, ProfileImageId = c.User.ProfileImageId
            }).ToListAsync();
        var latest = await db.Payments.AsNoTracking().OrderByDescending(p => p.CreatedAt).Take(8).Select(p => new PaymentDto
        {
            Id = p.Id, StripePaymentIntentId = p.StripePaymentIntentId, UserId = p.UserId, UserName = p.User.FirstName + " " + p.User.LastName, Purpose = p.Purpose,
            Description = p.Description, AmountCents = p.AmountCents, AmountChargedCents = p.AmountChargedCents, RefundedAmountCents = p.RefundedAmountCents,
            PlatformFeeCents = p.PlatformFeeCents, CoachPayoutCents = p.CoachPayoutCents, PayoutStatus = p.PayoutStatus, Currency = p.Currency, Status = p.Status,
            IsPaid = p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded, CreatedAt = p.CreatedAt, PaidAt = p.PaidAt,
            CanRefund = new ActionAvailability { Allowed = false, Reason = L.Text("Refunds are started from the transactions screen.") }
        }).ToListAsync();

        return new DashboardDto
        {
            ActiveUsers = activeUsers, VerifiedCoaches = coaches, MonthlyRevenueCents = revenue, ActiveTournaments = tournaments, PendingVerifications = pending,
            Activity = activity, PendingCoaches = pendingCoaches, LatestTransactions = latest
        };
    }

    public async Task<ContentStatsDto> GetContentStatsAsync()
    {
        var since = DateTime.UtcNow.AddDays(-30);
        var attempts = await db.PuzzleAttempts.Where(a => a.CreatedAt >= since).GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Solved = g.Count(a => a.Solved) }).FirstOrDefaultAsync();
        var themes = await db.PuzzleAttempts.Where(a => a.CreatedAt >= since).GroupBy(a => a.Puzzle.PuzzleTheme.Name)
            .Select(g => new ThemeAccuracyDto { ThemeName = g.Key, Attempts = g.Count(), Accuracy = g.Count(a => a.Solved) * 100.0 / g.Count() })
            .OrderByDescending(t => t.Attempts).Take(20).ToListAsync();
        return new ContentStatsDto
        {
            ActivePuzzles = await db.Puzzles.CountAsync(p => p.IsActive),
            TotalAttempts30Days = attempts?.Count ?? 0,
            AverageSuccessRate = attempts is { Count: > 0 } ? Math.Round(attempts.Solved * 100.0 / attempts.Count, 1) : 0,
            ActiveVideos = await db.VideoGuides.CountAsync(v => v.IsActive),
            ActiveCourses = await db.Courses.CountAsync(c => c.IsActive),
            LessonCompletions30Days = await db.LessonProgresses.CountAsync(p => p.CompletedAt >= since),
            ThemeStats = themes
        };
    }
}
