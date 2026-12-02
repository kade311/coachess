using System.Linq.Expressions;
using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Model.Enums;
using Coachess.Model.Exceptions;
using Coachess.Services.Database;
using Coachess.Services.Database.Entities;
using Coachess.Services.Infrastructure;
using Coachess.Services.Payments;
using Microsoft.EntityFrameworkCore;

namespace Coachess.Services.Services;

public static class CancellationPolicy
{
    public static readonly TimeSpan FreeCancellationWindow = TimeSpan.FromHours(24);

    public static bool UserCanCancelConfirmed(DateTime startsAt) => startsAt - DateTime.UtcNow >= FreeCancellationWindow;
}

public interface IBookingService
{
    Task<BookingDto> CreateAsync(CreateBookingRequest request);
    Task<PagedResult<BookingDto>> SearchMineAsync(BookingSearch search);
    Task<PagedResult<BookingDto>> SearchAllAsync(BookingSearch search);
    Task<BookingDto> GetAsync(int id);
    Task<BookingDto> CancelAsync(int id, string? reason);
    Task<BookingDto> CompleteAsync(int id, CompleteBookingRequest request);
}

public sealed class BookingService(
    CoachessDbContext db,
    ICurrentUserService currentUser,
    IRefundProcessor refunds,
    IMessagePublisher publisher) : IBookingService
{
    public async Task<BookingDto> CreateAsync(CreateBookingRequest request)
    {
        if (request.DurationMinutes is not (60 or 90 or 120))
        {
            throw new ValidationAppException(nameof(request.DurationMinutes), "Trajanje mora biti 60, 90 ili 120 minuta.");
        }

        if (request.Format == SessionFormat.PgnAnalysis && string.IsNullOrWhiteSpace(request.PgnText))
        {
            throw new ValidationAppException(nameof(request.PgnText), "Za asinhronu PGN analizu zalijepite PGN partije koju trener treba analizirati.");
        }

        var startsAt = DateTime.SpecifyKind(request.StartsAt, DateTimeKind.Utc);
        if (startsAt <= DateTime.UtcNow.AddHours(1))
        {
            throw new ValidationAppException(nameof(request.StartsAt), "Termin mora biti najmanje sat vremena u budućnosti.");
        }

        var coach = await db.CoachProfiles.AsNoTracking()
                        .Where(c => c.Id == request.CoachProfileId && c.VerificationStatus == VerificationStatus.Approved)
                        .Select(c => new { c.Id, c.UserId, c.SessionPriceCents }).FirstOrDefaultAsync()
                    ?? throw new NotFoundException("Trener nije pronađen ili nije verificiran.");
        if (coach.UserId == currentUser.UserId)
        {
            throw new BusinessException("Ne možete rezervisati trening kod samog sebe.");
        }

        var endsAt = startsAt.AddMinutes(request.DurationMinutes);
        if (!await CoachSchedule.FitsAvailabilityAsync(db, coach.Id, startsAt, endsAt))
        {
            throw new ValidationAppException(nameof(request.StartsAt), "Odabrani termin nije unutar radnog vremena trenera.");
        }

        var busy = await CoachSchedule.BusyIntervalsAsync(db, coach.Id, startsAt, endsAt);
        if (busy.Count > 0)
        {
            throw new ConflictException("Termin je u međuvremenu zauzet. Odaberite drugi termin.");
        }

        var studentOverlap = await db.TrainingBookings.AnyAsync(b => b.StudentUserId == currentUser.UserId
                                                                     && (b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed)
                                                                     && b.StartsAt < endsAt && b.EndsAt > startsAt);
        if (studentOverlap)
        {
            throw new ConflictException("Već imate rezervisan trening koji se preklapa sa ovim terminom.");
        }

        var booking = new TrainingBooking
        {
            CoachProfileId = coach.Id,
            StudentUserId = currentUser.UserId,
            StartsAt = startsAt,
            EndsAt = endsAt,
            DurationMinutes = request.DurationMinutes,
            Format = request.Format,
            Focus = request.Focus?.Trim(),
            PgnText = request.Format == SessionFormat.PgnAnalysis ? request.PgnText?.Trim() : null,
            PriceCents = PriceCalculator.ForDuration(coach.SessionPriceCents, request.DurationMinutes),
            Status = BookingStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await using var transaction = await db.Database.BeginTransactionAsync();
        db.TrainingBookings.Add(booking);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new ConflictException("Termin je u međuvremenu zauzet. Odaberite drugi termin.");
        }

        AuditTrail.Record(db, AuditEntityType.TrainingBooking, booking.Id, null, nameof(BookingStatus.Pending), currentUser.UserId, "Rezervacija kreirana, čeka uplatu");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await publisher.NotifyAsync(currentUser.UserId, "Rezervacija kreirana",
            $"Termin {booking.StartsAt:dd.MM.yyyy HH:mm} UTC je rezervisan. Potvrdite ga plaćanjem.", NotificationType.Booking);
        return await GetAsync(booking.Id);
    }

    public Task<PagedResult<BookingDto>> SearchMineAsync(BookingSearch search)
    {
        var userId = currentUser.UserId;
        var query = search.AsCoach
            ? db.TrainingBookings.AsNoTracking().Where(b => b.CoachProfile.UserId == userId)
            : db.TrainingBookings.AsNoTracking().Where(b => b.StudentUserId == userId);
        return PageAsync(query, search);
    }

    public Task<PagedResult<BookingDto>> SearchAllAsync(BookingSearch search) => PageAsync(db.TrainingBookings.AsNoTracking(), search);

    public async Task<BookingDto> GetAsync(int id)
    {
        var userId = currentUser.UserId;
        var isAdmin = currentUser.IsAdmin;
        return await db.TrainingBookings.AsNoTracking()
                   .Where(b => b.Id == id && (isAdmin || b.StudentUserId == userId || b.CoachProfile.UserId == userId))
                   .Select(ToDto(userId)).FirstOrDefaultAsync()
               ?? throw new NotFoundException("Rezervacija nije pronađena.");
    }

    public async Task<BookingDto> CancelAsync(int id, string? reason)
    {
        var booking = await db.TrainingBookings.Include(b => b.CoachProfile).Include(b => b.StudentUser).FirstOrDefaultAsync(b => b.Id == id)
                      ?? throw new NotFoundException("Rezervacija nije pronađena.");
        var userId = currentUser.UserId;
        var isStudent = booking.StudentUserId == userId;
        var isCoach = booking.CoachProfile.UserId == userId;
        if (!isStudent && !isCoach && !currentUser.IsAdmin)
        {
            throw new ForbiddenException("Nemate pravo otkazati ovu rezervaciju.");
        }

        BookingStateMachine.EnsureTransition(booking.Status, BookingStatus.Cancelled);
        if (!isStudent && string.IsNullOrWhiteSpace(reason))
        {
            throw new ValidationAppException("Reason", "Pri odbijanju ili otkazivanju od strane trenera/administratora razlog je obavezan.");
        }

        if (isStudent && !isCoach && !currentUser.IsAdmin && booking.Status == BookingStatus.Confirmed && !CancellationPolicy.UserCanCancelConfirmed(booking.StartsAt))
        {
            throw new BusinessException("Plaćeni trening možete otkazati najkasnije 24 sata prije početka. Za pomoć kontaktirajte trenera.");
        }

        var finalReason = string.IsNullOrWhiteSpace(reason) ? "Otkazao polaznik" : reason.Trim();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var payments = await refunds.LoadPaymentsAsync(PaymentPurpose.TrainingBooking, booking.Id);
        await refunds.CancelPendingAsync(payments);
        var refunded = await refunds.RefundRemainingAsync(payments, "Otkazivanje treninga: " + finalReason, userId);
        AuditTrail.Record(db, AuditEntityType.TrainingBooking, booking.Id, booking.Status.ToString(), nameof(BookingStatus.Cancelled), userId, finalReason);
        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAt = DateTime.UtcNow;
        booking.CancelledByUserId = userId;
        booking.CancellationReason = finalReason;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        var refundText = refunded > 0 ? $" Iznos od {refunded / 100m:0.00} EUR će biti vraćen na vašu karticu." : string.Empty;
        if (isStudent)
        {
            await publisher.NotifyAsync(booking.CoachProfile.UserId, "Trening otkazan",
                $"{booking.StudentUser.FirstName} {booking.StudentUser.LastName} je otkazao trening zakazan za {booking.StartsAt:dd.MM.yyyy HH:mm} UTC.", NotificationType.Booking);
        }

        if (!isStudent || currentUser.IsAdmin)
        {
            await publisher.NotifyAsync(booking.StudentUserId, isCoach ? "Trener je otkazao trening" : "Trening otkazan",
                $"Trening zakazan za {booking.StartsAt:dd.MM.yyyy HH:mm} UTC je otkazan. Razlog: {finalReason}.{refundText}", NotificationType.Booking, sendEmail: true);
        }
        else
        {
            await publisher.NotifyAsync(booking.StudentUserId, "Trening otkazan", "Vaš trening je otkazan." + refundText, NotificationType.Booking);
        }

        return await GetAsync(id);
    }

    public async Task<BookingDto> CompleteAsync(int id, CompleteBookingRequest request)
    {
        var booking = await db.TrainingBookings.Include(b => b.CoachProfile).FirstOrDefaultAsync(b => b.Id == id)
                      ?? throw new NotFoundException("Rezervacija nije pronađena.");
        if (booking.CoachProfile.UserId != currentUser.UserId && !currentUser.IsAdmin)
        {
            throw new ForbiddenException("Samo trener ili administrator može označiti trening završenim.");
        }

        BookingStateMachine.EnsureTransition(booking.Status, BookingStatus.Completed);
        if (booking.Format == SessionFormat.VideoCall && booking.StartsAt > DateTime.UtcNow)
        {
            throw new BusinessException("Video trening se može označiti završenim tek nakon termina održavanja.");
        }

        if (booking.Format == SessionFormat.PgnAnalysis && string.IsNullOrWhiteSpace(request.CoachFeedback))
        {
            throw new ValidationAppException(nameof(request.CoachFeedback), "Za PGN analizu unesite komentarisanu povratnu informaciju za polaznika.");
        }

        AuditTrail.Record(db, AuditEntityType.TrainingBooking, booking.Id, booking.Status.ToString(), nameof(BookingStatus.Completed), currentUser.UserId, "Trening održan");
        booking.Status = BookingStatus.Completed;
        booking.CompletedAt = DateTime.UtcNow;
        booking.CoachFeedback = request.CoachFeedback?.Trim();
        await db.SaveChangesAsync();
        await publisher.NotifyAsync(booking.StudentUserId, "Trening završen",
            "Vaš trening je označen kao završen. Sada možete ostaviti recenziju treneru.", NotificationType.Booking);
        return await GetAsync(id);
    }

    private async Task<PagedResult<BookingDto>> PageAsync(IQueryable<TrainingBooking> query, BookingSearch search)
    {
        if (search.Status.HasValue)
        {
            query = query.Where(b => b.Status == search.Status);
        }

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            var term = search.Search.Trim();
            query = query.Where(b => (b.CoachProfile.User.FirstName + " " + b.CoachProfile.User.LastName).Contains(term)
                                     || (b.StudentUser.FirstName + " " + b.StudentUser.LastName).Contains(term)
                                     || (b.Focus != null && b.Focus.Contains(term)));
        }

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(b => b.CreatedAt).Skip(search.Skip).Take(search.PageSize).Select(ToDto(currentUser.UserId)).ToListAsync();
        return new PagedResult<BookingDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    private static Expression<Func<TrainingBooking, BookingDto>> ToDto(int userId)
    {
        var cancelLimit = DateTime.UtcNow.Add(CancellationPolicy.FreeCancellationWindow);
        return b => new BookingDto
        {
            Id = b.Id,
            CoachProfileId = b.CoachProfileId,
            CoachName = b.CoachProfile.User.FirstName + " " + b.CoachProfile.User.LastName,
            CoachTitleCode = b.CoachProfile.FideTitle != null ? b.CoachProfile.FideTitle.Code : null,
            StudentName = b.StudentUser.FirstName + " " + b.StudentUser.LastName,
            StartsAt = b.StartsAt,
            DurationMinutes = b.DurationMinutes,
            Format = b.Format,
            Focus = b.Focus,
            PgnText = b.PgnText,
            CoachFeedback = b.CoachFeedback,
            PriceCents = b.PriceCents,
            Status = b.Status,
            IsPaid = b.Payments.Any(p => p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded || p.Status == PaymentStatus.Refunded),
            CancellationReason = b.CancellationReason,
            CreatedAt = b.CreatedAt,
            CanCancel = b.Status == BookingStatus.Pending || (b.Status == BookingStatus.Confirmed && (b.CoachProfile.UserId == userId || b.StartsAt >= cancelLimit)),
            CanReview = b.Status == BookingStatus.Completed && b.StudentUserId == userId && !b.CoachProfile.Reviews.Any(r => r.AuthorUserId == userId)
        };
    }
}

public interface IGroupSessionService
{
    Task<PagedResult<GroupSessionDto>> SearchAsync(GroupSessionSearch search);
    Task<GroupSessionDto> GetAsync(int id);
    Task<GroupSessionDto> CreateAsync(GroupSessionUpsertRequest request);
    Task<GroupSessionDto> UpdateAsync(int id, GroupSessionUpsertRequest request);
    Task<GroupSessionDto> CancelAsync(int id, ReasonRequest request);
    Task<GroupSessionDto> CompleteAsync(int id);
    Task<EnrollmentDto> EnrollAsync(int id);
    Task<EnrollmentDto> CancelEnrollmentAsync(int enrollmentId);
    Task<PagedResult<EnrollmentDto>> MyEnrollmentsAsync(BaseSearch search);
}

public sealed class GroupSessionService(
    CoachessDbContext db,
    ICurrentUserService currentUser,
    IRefundProcessor refunds,
    IMessagePublisher publisher) : IGroupSessionService
{
    public async Task<PagedResult<GroupSessionDto>> SearchAsync(GroupSessionSearch search)
    {
        var query = db.GroupSessions.AsNoTracking();
        if (search.UpcomingOnly)
        {
            var now = DateTime.UtcNow;
            query = query.Where(g => g.Status == GroupSessionStatus.Scheduled && g.StartsAt > now);
        }

        if (search.CoachProfileId.HasValue)
        {
            query = query.Where(g => g.CoachProfileId == search.CoachProfileId);
        }

        if (search.Level.HasValue)
        {
            query = query.Where(g => g.Level == search.Level);
        }

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(g => g.Title.Contains(search.Search) || (g.CoachProfile.User.FirstName + " " + g.CoachProfile.User.LastName).Contains(search.Search));
        }

        var total = await query.CountAsync();
        var items = await query.OrderBy(g => g.StartsAt).Skip(search.Skip).Take(search.PageSize).Select(ToDto(currentUser.UserId)).ToListAsync();
        return new PagedResult<GroupSessionDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<GroupSessionDto> GetAsync(int id) =>
        await db.GroupSessions.AsNoTracking().Where(g => g.Id == id).Select(ToDto(currentUser.UserId)).FirstOrDefaultAsync()
        ?? throw new NotFoundException("Grupna sesija nije pronađena.");

    public async Task<GroupSessionDto> CreateAsync(GroupSessionUpsertRequest request)
    {
        var coachId = await db.CoachProfiles.Where(c => c.UserId == currentUser.UserId && c.VerificationStatus == VerificationStatus.Approved)
                          .Select(c => (int?)c.Id).FirstOrDefaultAsync()
                      ?? throw new ForbiddenException("Grupne sesije mogu kreirati samo verificirani treneri.");
        var startsAt = DateTime.SpecifyKind(request.StartsAt, DateTimeKind.Utc);
        await ValidateScheduleAsync(coachId, startsAt, request.DurationMinutes, null);
        var session = new GroupSession
        {
            CoachProfileId = coachId,
            Title = request.Title.Trim(),
            Description = request.Description?.Trim(),
            Level = request.Level,
            StartsAt = startsAt,
            DurationMinutes = request.DurationMinutes,
            Capacity = request.Capacity,
            PricePerSeatCents = request.PricePerSeatCents,
            Status = GroupSessionStatus.Scheduled,
            CreatedAt = DateTime.UtcNow
        };
        db.GroupSessions.Add(session);
        await db.SaveChangesAsync();
        return await GetAsync(session.Id);
    }

    public async Task<GroupSessionDto> UpdateAsync(int id, GroupSessionUpsertRequest request)
    {
        var session = await LoadOwnedAsync(id);
        if (session.Status != GroupSessionStatus.Scheduled)
        {
            throw new BusinessException("Moguće je uređivati samo zakazane sesije.");
        }

        var taken = await db.GroupSessionEnrollments.CountAsync(e => e.GroupSessionId == id && (e.Status == BookingStatus.Pending || e.Status == BookingStatus.Confirmed));
        if (request.Capacity < taken)
        {
            throw new ValidationAppException(nameof(request.Capacity), $"Kapacitet ne može biti manji od broja prijavljenih ({taken}).");
        }

        if (taken > 0 && request.PricePerSeatCents != session.PricePerSeatCents)
        {
            throw new ValidationAppException(nameof(request.PricePerSeatCents), "Cijena se ne može mijenjati nakon što su se učesnici prijavili.");
        }

        var startsAt = DateTime.SpecifyKind(request.StartsAt, DateTimeKind.Utc);
        await ValidateScheduleAsync(session.CoachProfileId, startsAt, request.DurationMinutes, id);
        session.Title = request.Title.Trim();
        session.Description = request.Description?.Trim();
        session.Level = request.Level;
        session.StartsAt = startsAt;
        session.DurationMinutes = request.DurationMinutes;
        session.Capacity = request.Capacity;
        session.PricePerSeatCents = request.PricePerSeatCents;
        await db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task<GroupSessionDto> CancelAsync(int id, ReasonRequest request)
    {
        var session = await LoadOwnedAsync(id);
        if (session.Status != GroupSessionStatus.Scheduled)
        {
            throw new BusinessException("Otkazati se mogu samo zakazane sesije.");
        }

        var enrollments = await db.GroupSessionEnrollments.Include(e => e.Payments).ThenInclude(p => p.Refunds)
            .Where(e => e.GroupSessionId == id && (e.Status == BookingStatus.Pending || e.Status == BookingStatus.Confirmed)).ToListAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        foreach (var enrollment in enrollments)
        {
            await refunds.CancelPendingAsync(enrollment.Payments);
            await refunds.RefundRemainingAsync(enrollment.Payments, "Grupna sesija otkazana: " + request.Reason, currentUser.UserId);
            AuditTrail.Record(db, AuditEntityType.GroupEnrollment, enrollment.Id, enrollment.Status.ToString(), nameof(BookingStatus.Cancelled), currentUser.UserId, request.Reason);
            enrollment.Status = BookingStatus.Cancelled;
            enrollment.CancelledAt = DateTime.UtcNow;
            enrollment.CancelledByUserId = currentUser.UserId;
            enrollment.CancellationReason = request.Reason;
        }

        AuditTrail.Record(db, AuditEntityType.GroupSession, id, session.Status.ToString(), nameof(GroupSessionStatus.Cancelled), currentUser.UserId, request.Reason);
        session.Status = GroupSessionStatus.Cancelled;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        foreach (var enrollment in enrollments)
        {
            await publisher.NotifyAsync(enrollment.UserId, "Grupna sesija otkazana",
                $"Sesija '{session.Title}' je otkazana. Razlog: {request.Reason}. Uplaćeni iznos se vraća na vašu karticu.", NotificationType.Booking, sendEmail: true);
        }

        return await GetAsync(id);
    }

    public async Task<GroupSessionDto> CompleteAsync(int id)
    {
        var session = await LoadOwnedAsync(id);
        if (session.Status != GroupSessionStatus.Scheduled || session.StartsAt > DateTime.UtcNow)
        {
            throw new BusinessException("Sesiju je moguće označiti završenom tek nakon njenog početka.");
        }

        var enrollments = await db.GroupSessionEnrollments.Where(e => e.GroupSessionId == id && e.Status == BookingStatus.Confirmed).ToListAsync();
        foreach (var enrollment in enrollments)
        {
            AuditTrail.Record(db, AuditEntityType.GroupEnrollment, enrollment.Id, enrollment.Status.ToString(), nameof(BookingStatus.Completed), currentUser.UserId, "Sesija održana");
            enrollment.Status = BookingStatus.Completed;
        }

        AuditTrail.Record(db, AuditEntityType.GroupSession, id, session.Status.ToString(), nameof(GroupSessionStatus.Completed), currentUser.UserId, "Sesija održana");
        session.Status = GroupSessionStatus.Completed;
        await db.SaveChangesAsync();
        foreach (var enrollment in enrollments)
        {
            await publisher.NotifyAsync(enrollment.UserId, "Grupna sesija završena", $"Sesija '{session.Title}' je završena. Ostavite recenziju treneru!", NotificationType.Booking);
        }

        return await GetAsync(id);
    }

    public async Task<EnrollmentDto> EnrollAsync(int id)
    {
        var userId = currentUser.UserId;
        var session = await db.GroupSessions.Include(g => g.CoachProfile).FirstOrDefaultAsync(g => g.Id == id)
                      ?? throw new NotFoundException("Grupna sesija nije pronađena.");
        if (session.Status != GroupSessionStatus.Scheduled || session.StartsAt <= DateTime.UtcNow)
        {
            throw new BusinessException("Prijave za ovu sesiju su zatvorene.");
        }

        if (session.CoachProfile.UserId == userId)
        {
            throw new BusinessException("Ne možete se prijaviti na vlastitu sesiju.");
        }

        if (await db.GroupSessionEnrollments.AnyAsync(e => e.GroupSessionId == id && e.UserId == userId && e.Status != BookingStatus.Cancelled))
        {
            throw new ConflictException("Već ste prijavljeni na ovu sesiju.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var taken = await db.GroupSessionEnrollments.CountAsync(e => e.GroupSessionId == id && (e.Status == BookingStatus.Pending || e.Status == BookingStatus.Confirmed));
        if (taken >= session.Capacity)
        {
            throw new ConflictException("Nema slobodnih mjesta na ovoj sesiji.");
        }

        var free = session.PricePerSeatCents == 0;
        var enrollment = new GroupSessionEnrollment
        {
            GroupSessionId = id,
            UserId = userId,
            PriceCents = session.PricePerSeatCents,
            Status = free ? BookingStatus.Confirmed : BookingStatus.Pending,
            ConfirmedAt = free ? DateTime.UtcNow : null,
            CreatedAt = DateTime.UtcNow
        };
        db.GroupSessionEnrollments.Add(enrollment);
        await db.SaveChangesAsync();
        AuditTrail.Record(db, AuditEntityType.GroupEnrollment, enrollment.Id, null, enrollment.Status.ToString(), userId, free ? "Besplatna prijava" : "Prijava kreirana, čeka uplatu");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await publisher.NotifyAsync(userId, "Prijava na grupnu sesiju",
            free ? $"Prijavljeni ste na '{session.Title}'." : $"Mjesto na '{session.Title}' je rezervisano. Potvrdite ga plaćanjem.", NotificationType.Booking);
        return await LoadEnrollmentAsync(enrollment.Id);
    }

    public async Task<EnrollmentDto> CancelEnrollmentAsync(int enrollmentId)
    {
        var enrollment = await db.GroupSessionEnrollments.Include(e => e.GroupSession).ThenInclude(g => g.CoachProfile)
                             .FirstOrDefaultAsync(e => e.Id == enrollmentId && (e.UserId == currentUser.UserId || currentUser.IsAdmin))
                         ?? throw new NotFoundException("Prijava nije pronađena.");
        BookingStateMachine.EnsureTransition(enrollment.Status, BookingStatus.Cancelled);
        if (!currentUser.IsAdmin && enrollment.Status == BookingStatus.Confirmed && !CancellationPolicy.UserCanCancelConfirmed(enrollment.GroupSession.StartsAt))
        {
            throw new BusinessException("Plaćenu prijavu možete otkazati najkasnije 24 sata prije početka sesije.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        var payments = await refunds.LoadPaymentsAsync(PaymentPurpose.GroupSession, enrollment.Id);
        await refunds.CancelPendingAsync(payments);
        await refunds.RefundRemainingAsync(payments, "Otkazivanje prijave na grupnu sesiju", currentUser.UserId);
        AuditTrail.Record(db, AuditEntityType.GroupEnrollment, enrollment.Id, enrollment.Status.ToString(), nameof(BookingStatus.Cancelled), currentUser.UserId, "Otkazao učesnik");
        enrollment.Status = BookingStatus.Cancelled;
        enrollment.CancelledAt = DateTime.UtcNow;
        enrollment.CancelledByUserId = currentUser.UserId;
        enrollment.CancellationReason = "Otkazao učesnik";
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await publisher.NotifyAsync(enrollment.GroupSession.CoachProfile.UserId, "Otkazana prijava", $"Jedan učesnik je otkazao mjesto na '{enrollment.GroupSession.Title}'.", NotificationType.Booking);
        return await LoadEnrollmentAsync(enrollment.Id);
    }

    public async Task<PagedResult<EnrollmentDto>> MyEnrollmentsAsync(BaseSearch search)
    {
        var query = db.GroupSessionEnrollments.AsNoTracking().Where(e => e.UserId == currentUser.UserId);
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(e => e.GroupSession.Title.Contains(search.Search));
        }

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(e => e.CreatedAt).Skip(search.Skip).Take(search.PageSize).Select(EnrollmentToDto).ToListAsync();
        return new PagedResult<EnrollmentDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    private async Task ValidateScheduleAsync(int coachId, DateTime startsAt, int duration, int? sessionId)
    {
        if (startsAt <= DateTime.UtcNow.AddHours(2))
        {
            throw new ValidationAppException("StartsAt", "Sesija mora početi najmanje 2 sata od sada.");
        }

        var end = startsAt.AddMinutes(duration);
        var overlapping = await db.GroupSessions.AnyAsync(g => g.CoachProfileId == coachId && g.Id != sessionId && g.Status == GroupSessionStatus.Scheduled
                                                               && g.StartsAt < end && g.StartsAt.AddMinutes(g.DurationMinutes) > startsAt)
                          || await db.TrainingBookings.AnyAsync(b => b.CoachProfileId == coachId && (b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed)
                                                                     && b.StartsAt < end && b.EndsAt > startsAt);
        if (overlapping)
        {
            throw new ConflictException("Termin se preklapa sa drugom vašom sesijom ili individualnim treningom.");
        }
    }

    private async Task<GroupSession> LoadOwnedAsync(int id)
    {
        var session = await db.GroupSessions.Include(g => g.CoachProfile).FirstOrDefaultAsync(g => g.Id == id)
                      ?? throw new NotFoundException("Grupna sesija nije pronađena.");
        if (session.CoachProfile.UserId != currentUser.UserId && !currentUser.IsAdmin)
        {
            throw new ForbiddenException("Samo trener sesije ili administrator može upravljati ovom sesijom.");
        }

        return session;
    }

    private async Task<EnrollmentDto> LoadEnrollmentAsync(int id) =>
        await db.GroupSessionEnrollments.AsNoTracking().Where(e => e.Id == id).Select(EnrollmentToDto).SingleAsync();

    private static readonly Expression<Func<GroupSessionEnrollment, EnrollmentDto>> EnrollmentToDto = e => new EnrollmentDto
    {
        Id = e.Id,
        GroupSessionId = e.GroupSessionId,
        SessionTitle = e.GroupSession.Title,
        CoachName = e.GroupSession.CoachProfile.User.FirstName + " " + e.GroupSession.CoachProfile.User.LastName,
        StartsAt = e.GroupSession.StartsAt,
        Status = e.Status,
        PriceCents = e.PriceCents,
        IsPaid = e.Payments.Any(p => p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded || p.Status == PaymentStatus.Refunded)
    };

    private static Expression<Func<GroupSession, GroupSessionDto>> ToDto(int userId) => g => new GroupSessionDto
    {
        Id = g.Id,
        CoachProfileId = g.CoachProfileId,
        CoachName = g.CoachProfile.User.FirstName + " " + g.CoachProfile.User.LastName,
        CoachTitleCode = g.CoachProfile.FideTitle != null ? g.CoachProfile.FideTitle.Code : null,
        Title = g.Title,
        Description = g.Description,
        Level = g.Level,
        StartsAt = g.StartsAt,
        DurationMinutes = g.DurationMinutes,
        Capacity = g.Capacity,
        TakenSeats = g.Enrollments.Count(e => e.Status == BookingStatus.Pending || e.Status == BookingStatus.Confirmed || e.Status == BookingStatus.Completed),
        RemainingSeats = g.Capacity - g.Enrollments.Count(e => e.Status == BookingStatus.Pending || e.Status == BookingStatus.Confirmed || e.Status == BookingStatus.Completed),
        PricePerSeatCents = g.PricePerSeatCents,
        Status = g.Status,
        MyEnrollmentStatus = g.Enrollments.Where(e => e.UserId == userId).OrderByDescending(e => e.CreatedAt).Select(e => (BookingStatus?)e.Status).FirstOrDefault(),
        MyEnrollmentId = g.Enrollments.Where(e => e.UserId == userId).OrderByDescending(e => e.CreatedAt).Select(e => (int?)e.Id).FirstOrDefault(),
        IsPaid = g.Enrollments.Where(e => e.UserId == userId).SelectMany(e => e.Payments).Any(p => p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded)
    };
}

public interface IReviewService
{
    Task<ReviewSummaryDto> GetForCoachAsync(int coachId, BaseSearch search);
    Task<ReviewDto> CreateAsync(int coachId, CreateReviewRequest request);
}

public sealed class ReviewService(CoachessDbContext db, ICurrentUserService currentUser, IMessagePublisher publisher) : IReviewService
{
    public async Task<ReviewSummaryDto> GetForCoachAsync(int coachId, BaseSearch search)
    {
        var query = db.Reviews.AsNoTracking().Where(r => r.CoachProfileId == coachId);
        var stats = await query.GroupBy(_ => 1).Select(g => new { Avg = g.Average(r => (double)r.Rating), Count = g.Count() }).FirstOrDefaultAsync();
        var items = await query.OrderByDescending(r => r.CreatedAt).Skip(search.Skip).Take(search.PageSize)
            .Select(r => new ReviewDto
            {
                Id = r.Id, AuthorName = r.AuthorUser.FirstName + " " + r.AuthorUser.LastName, AuthorImageId = r.AuthorUser.ProfileImageId,
                Rating = r.Rating, Comment = r.Comment, CreatedAt = r.CreatedAt
            }).ToListAsync();
        return new ReviewSummaryDto
        {
            AverageRating = Math.Round(stats?.Avg ?? 0, 2),
            TotalCount = stats?.Count ?? 0,
            CanReview = await CanReviewAsync(coachId),
            Reviews = new PagedResult<ReviewDto> { Items = items, TotalCount = stats?.Count ?? 0, Page = search.Page, PageSize = search.PageSize }
        };
    }

    public async Task<ReviewDto> CreateAsync(int coachId, CreateReviewRequest request)
    {
        var availability = await CanReviewAsync(coachId);
        if (!availability.Allowed)
        {
            throw new BusinessException(availability.Reason!);
        }

        var review = new Review { CoachProfileId = coachId, AuthorUserId = currentUser.UserId, Rating = request.Rating, Comment = request.Comment.Trim(), CreatedAt = DateTime.UtcNow };
        db.Reviews.Add(review);
        await db.SaveChangesAsync();
        var coachUserId = await db.CoachProfiles.Where(c => c.Id == coachId).Select(c => c.UserId).SingleAsync();
        await publisher.NotifyAsync(coachUserId, "Nova recenzija", $"Dobili ste novu recenziju sa ocjenom {request.Rating}/5.", NotificationType.Booking);
        return await db.Reviews.AsNoTracking().Where(r => r.Id == review.Id).Select(r => new ReviewDto
        {
            Id = r.Id, AuthorName = r.AuthorUser.FirstName + " " + r.AuthorUser.LastName, AuthorImageId = r.AuthorUser.ProfileImageId,
            Rating = r.Rating, Comment = r.Comment, CreatedAt = r.CreatedAt
        }).SingleAsync();
    }

    private async Task<ActionAvailability> CanReviewAsync(int coachId)
    {
        var userId = currentUser.UserId;
        var coach = await db.CoachProfiles.AsNoTracking().Where(c => c.Id == coachId).Select(c => new { c.UserId }).FirstOrDefaultAsync()
                    ?? throw new NotFoundException("Trener nije pronađen.");
        if (coach.UserId == userId)
        {
            return ActionAvailability.No("Ne možete ocijeniti sami sebe.");
        }

        if (await db.Reviews.AnyAsync(r => r.CoachProfileId == coachId && r.AuthorUserId == userId))
        {
            return ActionAvailability.No("Već ste ostavili recenziju za ovog trenera.");
        }

        var hasCompleted = await db.TrainingBookings.AnyAsync(b => b.CoachProfileId == coachId && b.StudentUserId == userId && b.Status == BookingStatus.Completed)
                           || await db.GroupSessionEnrollments.AnyAsync(e => e.GroupSession.CoachProfileId == coachId && e.UserId == userId && e.Status == BookingStatus.Completed);
        return hasCompleted
            ? ActionAvailability.Yes()
            : ActionAvailability.No("Recenziju možete ostaviti tek nakon završene individualne ili grupne sesije s ovim trenerom.");
    }
}
