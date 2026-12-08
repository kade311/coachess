using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Model.Enums;
using Coachess.Model.Exceptions;
using Coachess.Model.Localization;
using Coachess.Services.Database.Entities;
using Coachess.Services.Database;
using Coachess.Services.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Coachess.Services.Services;

public interface ICoachService
{
    Task<PagedResult<CoachListItemDto>> SearchAsync(CoachSearch search);
    Task<CoachDetailsDto> GetAsync(int id);
    Task<CoachVerificationDetailsDto?> GetMyApplicationAsync();
    Task<CoachVerificationDetailsDto> ApplyAsync(CoachApplicationRequest request);
    Task<CoachDocumentDto> AddDocumentAsync(int fileId, int documentTypeId);
    Task<PagedResult<CoachVerificationListItemDto>> SearchVerificationsAsync(CoachVerificationSearch search);
    Task<CoachVerificationDetailsDto> GetVerificationAsync(int id);
    Task<CoachVerificationDetailsDto> ApproveAsync(int id);
    Task<CoachVerificationDetailsDto> RejectAsync(int id, ReasonRequest request);
    Task<IReadOnlyList<CoachAvailabilityDto>> GetAvailabilityAsync(int coachId);
    Task<CoachAvailabilityDto> AddAvailabilityAsync(CoachAvailabilityRequest request);
    Task DeleteAvailabilityAsync(int id);
    Task<IReadOnlyList<TimeSlotDto>> GetSlotsAsync(int coachId, DateOnly date, int durationMinutes);
}

public sealed class CoachService(CoachessDbContext db, ICurrentUserService currentUser, IMessagePublisher publisher) : ICoachService
{
    public const int SlotStepMinutes = 30;

    public async Task<PagedResult<CoachListItemDto>> SearchAsync(CoachSearch search)
    {
        var query = db.CoachProfiles.AsNoTracking().Where(c => c.VerificationStatus == VerificationStatus.Approved && c.User.IsActive);
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            var term = search.Search.Trim();
            query = query.Where(c => (c.User.FirstName + " " + c.User.LastName).Contains(term) || c.Specialization.Name.Contains(term));
        }

        if (search.SpecializationId.HasValue)
        {
            query = query.Where(c => c.SpecializationId == search.SpecializationId);
        }

        if (search.FideTitleId.HasValue)
        {
            query = query.Where(c => c.FideTitleId == search.FideTitleId);
        }

        if (search.CountryId.HasValue)
        {
            query = query.Where(c => c.User.CountryId == search.CountryId);
        }

        if (search.MinAverageRating.HasValue)
        {
            query = query.Where(c => (c.Reviews.Select(r => (double?)r.Rating).Average() ?? 0) >= search.MinAverageRating);
        }

        query = search.SortBy switch
        {
            "price" => query.OrderBy(c => c.SessionPriceCents),
            "fide" => query.OrderByDescending(c => c.FideRating),
            "reviews" => query.OrderByDescending(c => c.Reviews.Count),
            _ => query.OrderByDescending(c => c.Reviews.Select(r => (double?)r.Rating).Average() ?? 0).ThenByDescending(c => c.Reviews.Count)
        };

        var total = await query.CountAsync();
        var items = await query.Skip(search.Skip).Take(search.PageSize).Select(Projections.CoachListItem).ToListAsync();
        return new PagedResult<CoachListItemDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<CoachDetailsDto> GetAsync(int id)
    {
        var now = DateTime.UtcNow;
        var item = await db.CoachProfiles.AsNoTracking()
                       .Where(c => c.Id == id && (c.VerificationStatus == VerificationStatus.Approved || c.UserId == currentUser.UserId || currentUser.IsAdmin))
                       .Select(Projections.CoachListItem).FirstOrDefaultAsync()
                   ?? throw new NotFoundException(L.T($"Coach not found."));
        var extra = await db.CoachProfiles.AsNoTracking().Where(c => c.Id == id).Select(c => new
        {
            c.FideId,
            c.YearsExperience,
            c.Biography,
            c.Methodology,
            c.CompetitiveExperience,
            CompletedSessions = c.Bookings.Count(b => b.Status == BookingStatus.Completed) + c.GroupSessions.Count(g => g.Status == GroupSessionStatus.Completed),
            VideoCount = c.VideoGuides.Count(v => v.IsActive),
            Upcoming = c.GroupSessions.Count(g => g.Status == GroupSessionStatus.Scheduled && g.StartsAt > now)
        }).SingleAsync();
        return new CoachDetailsDto
        {
            Id = item.Id, UserId = item.UserId, FullName = item.FullName, FideTitleCode = item.FideTitleCode, FideTitleName = item.FideTitleName,
            FideRating = item.FideRating, SpecializationName = item.SpecializationName, AverageRating = item.AverageRating, ReviewCount = item.ReviewCount,
            StudentCount = item.StudentCount, SessionPriceCents = item.SessionPriceCents, ProfileImageId = item.ProfileImageId, CountryName = item.CountryName,
            FideId = extra.FideId, YearsExperience = extra.YearsExperience, Biography = extra.Biography, Methodology = extra.Methodology,
            CompetitiveExperience = extra.CompetitiveExperience, CompletedSessions = extra.CompletedSessions, VideoCount = extra.VideoCount,
            UpcomingGroupSessions = extra.Upcoming
        };
    }

    public async Task<CoachVerificationDetailsDto?> GetMyApplicationAsync()
    {
        var id = await db.CoachProfiles.Where(c => c.UserId == currentUser.UserId).Select(c => (int?)c.Id).FirstOrDefaultAsync();
        return id.HasValue ? await LoadVerificationAsync(id.Value) : null;
    }

    public async Task<CoachVerificationDetailsDto> ApplyAsync(CoachApplicationRequest request)
    {
        if (!await db.Specializations.AnyAsync(s => s.Id == request.SpecializationId))
        {
            throw new ValidationAppException(nameof(request.SpecializationId), L.T($"The selected specialization does not exist."));
        }

        if (request.FideTitleId.HasValue && !await db.FideTitles.AnyAsync(t => t.Id == request.FideTitleId))
        {
            throw new ValidationAppException(nameof(request.FideTitleId), L.T($"The selected FIDE title does not exist."));
        }

        var profile = await db.CoachProfiles.FirstOrDefaultAsync(c => c.UserId == currentUser.UserId);
        if (profile is { VerificationStatus: VerificationStatus.Pending })
        {
            throw new ConflictException(L.T($"Your application is already waiting for verification."));
        }

        var isNew = profile is null;
        profile ??= new CoachProfile { UserId = currentUser.UserId };
        var previous = profile.VerificationStatus;
        profile.FideTitleId = request.FideTitleId;
        profile.FideId = request.FideId;
        profile.FideRating = request.FideRating;
        profile.YearsExperience = request.YearsExperience;
        profile.SpecializationId = request.SpecializationId;
        profile.Biography = request.Biography.Trim();
        profile.Methodology = request.Methodology?.Trim();
        profile.CompetitiveExperience = request.CompetitiveExperience?.Trim();
        profile.SessionPriceCents = request.SessionPriceCents;
        if (isNew || previous == VerificationStatus.Rejected)
        {
            profile.VerificationStatus = VerificationStatus.Pending;
            profile.SubmittedAt = DateTime.UtcNow;
            profile.ReviewedAt = null;
            profile.ReviewedByUserId = null;
            profile.RejectionReason = null;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (isNew)
        {
            db.CoachProfiles.Add(profile);
        }

        await db.SaveChangesAsync();
        if (profile.VerificationStatus == VerificationStatus.Pending)
        {
            AuditTrail.Record(db, AuditEntityType.CoachVerification, profile.Id, isNew ? null : previous.ToString(), nameof(VerificationStatus.Pending), currentUser.UserId, "Application submitted");
            await db.SaveChangesAsync();
        }

        await transaction.CommitAsync();
        return await LoadVerificationAsync(profile.Id);
    }

    public async Task<CoachDocumentDto> AddDocumentAsync(int fileId, int documentTypeId)
    {
        var profile = await db.CoachProfiles.FirstOrDefaultAsync(c => c.UserId == currentUser.UserId)
                      ?? throw new BusinessException(L.T($"Submit a coach application first."));
        var file = await db.StoredFiles.AsNoTracking().Where(f => f.Id == fileId && f.OwnerUserId == currentUser.UserId && f.Category == FileCategory.CoachDocument)
                       .Select(f => new { f.Id, f.FileName, f.ContentType, f.SizeBytes }).FirstOrDefaultAsync()
                   ?? throw new NotFoundException(L.T($"Document not found."));
        var typeName = await db.DocumentTypes.Where(t => t.Id == documentTypeId).Select(t => t.Name).FirstOrDefaultAsync()
                       ?? throw new ValidationAppException("documentTypeId", L.T($"Choose a document type from the list."));
        var document = new CoachDocument { CoachProfileId = profile.Id, DocumentTypeId = documentTypeId, StoredFileId = file.Id, UploadedAt = DateTime.UtcNow };
        db.CoachDocuments.Add(document);
        await db.SaveChangesAsync();
        return new CoachDocumentDto { Id = document.Id, DocumentTypeName = typeName, FileName = file.FileName, ContentType = file.ContentType, SizeBytes = file.SizeBytes, UploadedAt = document.UploadedAt };
    }

    public async Task<PagedResult<CoachVerificationListItemDto>> SearchVerificationsAsync(CoachVerificationSearch search)
    {
        var query = db.CoachProfiles.AsNoTracking();
        if (search.Status.HasValue)
        {
            query = query.Where(c => c.VerificationStatus == search.Status);
        }

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            var term = search.Search.Trim();
            query = query.Where(c => (c.User.FirstName + " " + c.User.LastName).Contains(term) || (c.FideId != null && c.FideId.Contains(term)));
        }

        var total = await query.CountAsync();
        var items = await query.OrderBy(c => c.VerificationStatus).ThenByDescending(c => c.SubmittedAt).Skip(search.Skip).Take(search.PageSize)
            .Select(c => new CoachVerificationListItemDto
            {
                Id = c.Id,
                FullName = c.User.FirstName + " " + c.User.LastName,
                FideTitleCode = c.FideTitle != null ? c.FideTitle.Code : null,
                FideRating = c.FideRating,
                Status = c.VerificationStatus,
                SubmittedAt = c.SubmittedAt,
                ProfileImageId = c.User.ProfileImageId
            }).ToListAsync();
        return new PagedResult<CoachVerificationListItemDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public Task<CoachVerificationDetailsDto> GetVerificationAsync(int id) => LoadVerificationAsync(id);

    public async Task<CoachVerificationDetailsDto> ApproveAsync(int id)
    {
        var profile = await db.CoachProfiles.Include(c => c.User).ThenInclude(u => u.UserRoles).FirstOrDefaultAsync(c => c.Id == id)
                      ?? throw new NotFoundException(L.T($"Coach application not found."));
        VerificationStateMachine.EnsureCanReview(profile.VerificationStatus);
        if (!await db.CoachDocuments.AnyAsync(d => d.CoachProfileId == id))
        {
            throw new BusinessException(L.T($"The application cannot be approved without submitted documents."));
        }

        profile.VerificationStatus = VerificationStatus.Approved;
        profile.ReviewedAt = DateTime.UtcNow;
        profile.ReviewedByUserId = currentUser.UserId;
        profile.RejectionReason = null;
        var coachRoleId = await db.Roles.Where(r => r.Name == Roles.Coach).Select(r => r.Id).SingleAsync();
        if (profile.User.UserRoles.All(r => r.RoleId != coachRoleId))
        {
            profile.User.UserRoles.Add(new UserRole { UserId = profile.UserId, RoleId = coachRoleId });
        }

        AuditTrail.Record(db, AuditEntityType.CoachVerification, id, nameof(VerificationStatus.Pending), nameof(VerificationStatus.Approved), currentUser.UserId, "Profile verified and published");
        await db.SaveChangesAsync();
        await publisher.NotifyAsync(profile.UserId, $"Coach profile approved",
            $"Congratulations! Your coach profile is verified and now visible to all users. Sign out and sign in again to get the coach options.",
            NotificationType.Verification, sendEmail: true);
        return await LoadVerificationAsync(id);
    }

    public async Task<CoachVerificationDetailsDto> RejectAsync(int id, ReasonRequest request)
    {
        var profile = await db.CoachProfiles.FirstOrDefaultAsync(c => c.Id == id) ?? throw new NotFoundException(L.T($"Coach application not found."));
        VerificationStateMachine.EnsureCanReview(profile.VerificationStatus);
        profile.VerificationStatus = VerificationStatus.Rejected;
        profile.ReviewedAt = DateTime.UtcNow;
        profile.ReviewedByUserId = currentUser.UserId;
        profile.RejectionReason = request.Reason.Trim();
        AuditTrail.Record(db, AuditEntityType.CoachVerification, id, nameof(VerificationStatus.Pending), nameof(VerificationStatus.Rejected), currentUser.UserId, profile.RejectionReason);
        await db.SaveChangesAsync();
        await publisher.NotifyAsync(profile.UserId, $"Coach application rejected",
            $"Your coach application was rejected. Reason: {profile.RejectionReason}. You can correct the data and submit the application again.",
            NotificationType.Verification, sendEmail: true);
        return await LoadVerificationAsync(id);
    }

    public async Task<IReadOnlyList<CoachAvailabilityDto>> GetAvailabilityAsync(int coachId) =>
        await db.CoachAvailabilities.AsNoTracking().Where(a => a.CoachProfileId == coachId)
            .OrderBy(a => a.DayOfWeek).ThenBy(a => a.StartTime)
            .Select(a => new CoachAvailabilityDto { Id = a.Id, DayOfWeek = a.DayOfWeek, StartTime = a.StartTime, EndTime = a.EndTime })
            .ToListAsync();

    public async Task<CoachAvailabilityDto> AddAvailabilityAsync(CoachAvailabilityRequest request)
    {
        var coachId = await RequireApprovedCoachIdAsync();
        if (request.EndTime <= request.StartTime || (request.EndTime - request.StartTime).TotalMinutes < 60)
        {
            throw new ValidationAppException(nameof(request.EndTime), L.T($"The end must be at least 60 minutes after the start."));
        }

        var overlaps = await db.CoachAvailabilities.AnyAsync(a => a.CoachProfileId == coachId && a.DayOfWeek == request.DayOfWeek
                                                                  && a.StartTime < request.EndTime && request.StartTime < a.EndTime);
        if (overlaps)
        {
            throw new ConflictException(L.T($"This interval overlaps with existing availability."));
        }

        var entity = new CoachAvailability { CoachProfileId = coachId, DayOfWeek = request.DayOfWeek, StartTime = request.StartTime, EndTime = request.EndTime };
        db.CoachAvailabilities.Add(entity);
        await db.SaveChangesAsync();
        return new CoachAvailabilityDto { Id = entity.Id, DayOfWeek = entity.DayOfWeek, StartTime = entity.StartTime, EndTime = entity.EndTime };
    }

    public async Task DeleteAvailabilityAsync(int id)
    {
        var coachId = await RequireApprovedCoachIdAsync();
        var deleted = await db.CoachAvailabilities.Where(a => a.Id == id && a.CoachProfileId == coachId).ExecuteDeleteAsync();
        if (deleted == 0)
        {
            throw new NotFoundException(L.T($"Availability interval not found."));
        }
    }

    public async Task<IReadOnlyList<TimeSlotDto>> GetSlotsAsync(int coachId, DateOnly date, int durationMinutes)
    {
        if (durationMinutes is not (60 or 90 or 120))
        {
            throw new ValidationAppException("durationMinutes", L.T($"The duration must be 60, 90 or 120 minutes."));
        }

        var windows = await db.CoachAvailabilities.AsNoTracking()
            .Where(a => a.CoachProfileId == coachId && a.DayOfWeek == date.DayOfWeek && a.CoachProfile.VerificationStatus == VerificationStatus.Approved)
            .Select(a => new { a.StartTime, a.EndTime }).ToListAsync();
        var dayStart = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var dayEnd = dayStart.AddDays(1);
        var busy = await CoachSchedule.BusyIntervalsAsync(db, coachId, dayStart, dayEnd);
        var now = DateTime.UtcNow;
        var slots = new List<TimeSlotDto>();
        foreach (var w in windows.OrderBy(w => w.StartTime))
        {
            var start = date.ToDateTime(w.StartTime, DateTimeKind.Utc);
            var windowEnd = date.ToDateTime(w.EndTime, DateTimeKind.Utc);
            for (var s = start; s.AddMinutes(durationMinutes) <= windowEnd; s = s.AddMinutes(SlotStepMinutes))
            {
                var e = s.AddMinutes(durationMinutes);
                var free = s > now.AddHours(1) && !busy.Any(b => b.Start < e && s < b.End);
                slots.Add(new TimeSlotDto { StartsAt = s, EndsAt = e, IsAvailable = free });
            }
        }

        return slots;
    }

    private async Task<int> RequireApprovedCoachIdAsync() =>
        await db.CoachProfiles.Where(c => c.UserId == currentUser.UserId && c.VerificationStatus == VerificationStatus.Approved)
            .Select(c => (int?)c.Id).FirstOrDefaultAsync()
        ?? throw new ForbiddenException(L.T($"This action is available only to verified coaches."));

    private async Task<CoachVerificationDetailsDto> LoadVerificationAsync(int id)
    {
        var profile = await db.CoachProfiles.AsNoTracking().Where(c => c.Id == id).Select(c => new CoachVerificationDetailsDto
        {
            Id = c.Id,
            FullName = c.User.FirstName + " " + c.User.LastName,
            Email = c.User.Email,
            CountryName = c.User.Country != null ? c.User.Country.Name : null,
            FideTitleName = c.FideTitle != null ? c.FideTitle.Code + " – " + c.FideTitle.Name : null,
            FideId = c.FideId,
            FideRating = c.FideRating,
            YearsExperience = c.YearsExperience,
            SpecializationName = c.Specialization.Name,
            Biography = c.Biography,
            Methodology = c.Methodology,
            CompetitiveExperience = c.CompetitiveExperience,
            Status = c.VerificationStatus,
            SubmittedAt = c.SubmittedAt,
            ReviewedAt = c.ReviewedAt,
            ReviewedByName = c.ReviewedByUser != null ? c.ReviewedByUser.FirstName + " " + c.ReviewedByUser.LastName : null,
            RejectionReason = c.RejectionReason,
            ProfileImageId = c.User.ProfileImageId,
            Documents = c.Documents.OrderBy(d => d.UploadedAt).Select(d => new CoachDocumentDto
            {
                Id = d.StoredFileId,
                DocumentTypeName = d.DocumentType.Name,
                FileName = d.StoredFile.FileName,
                ContentType = d.StoredFile.ContentType,
                SizeBytes = d.StoredFile.SizeBytes,
                UploadedAt = d.UploadedAt
            }).ToList()
        }).FirstOrDefaultAsync() ?? throw new NotFoundException(L.T($"Coach application not found."));
        return profile;
    }
}

public static class CoachSchedule
{
    public static async Task<List<(DateTime Start, DateTime End)>> BusyIntervalsAsync(CoachessDbContext db, int coachId, DateTime from, DateTime to, int? excludeBookingId = null)
    {
        var bookings = await db.TrainingBookings.AsNoTracking()
            .Where(b => b.CoachProfileId == coachId && b.Id != excludeBookingId && (b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed) && b.StartsAt < to && b.EndsAt > from)
            .Select(b => new { b.StartsAt, b.EndsAt }).ToListAsync();
        var groups = await db.GroupSessions.AsNoTracking()
            .Where(g => g.CoachProfileId == coachId && g.Status == GroupSessionStatus.Scheduled && g.StartsAt < to && g.StartsAt.AddMinutes(g.DurationMinutes) > from)
            .Select(g => new { g.StartsAt, g.DurationMinutes }).ToListAsync();
        return bookings.Select(b => (b.StartsAt, b.EndsAt))
            .Concat(groups.Select(g => (g.StartsAt, g.StartsAt.AddMinutes(g.DurationMinutes))))
            .ToList();
    }

    public static async Task<bool> FitsAvailabilityAsync(CoachessDbContext db, int coachId, DateTime start, DateTime end)
    {
        if (start.Date != end.AddTicks(-1).Date)
        {
            return false;
        }

        var startTime = TimeOnly.FromDateTime(start);
        var endTime = TimeOnly.FromDateTime(end.AddTicks(-1));
        return await db.CoachAvailabilities.AnyAsync(a => a.CoachProfileId == coachId && a.DayOfWeek == start.DayOfWeek
                                                          && a.StartTime <= startTime && a.EndTime > endTime);
    }
}
