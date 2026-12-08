using System.Linq.Expressions;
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

public static class Premium
{
    public static Task<bool> IsPremiumAsync(CoachessDbContext db, int userId)
    {
        var now = DateTime.UtcNow;
        return db.Subscriptions.AnyAsync(s => s.UserId == userId && s.Status == SubscriptionStatus.Active && s.EndsAt > now);
    }
}

public interface IVideoGuideService
{
    Task<PagedResult<VideoGuideDto>> SearchAsync(VideoGuideSearch search);
    Task<VideoGuideDto> GetAsync(int id);
    Task<VideoGuideDto> OpenAsync(int id);
    Task<VideoGuideDto> CreateAsync(VideoGuideUpsertRequest request);
    Task<VideoGuideDto> UpdateAsync(int id, VideoGuideUpsertRequest request);
    Task DeleteAsync(int id);
}

public sealed class VideoGuideService(CoachessDbContext db, ICurrentUserService currentUser) : IVideoGuideService
{
    public async Task<PagedResult<VideoGuideDto>> SearchAsync(VideoGuideSearch search)
    {
        var query = db.VideoGuides.AsNoTracking();
        if (!(search.IncludeInactive && currentUser.IsAdmin))
        {
            query = query.Where(v => v.IsActive);
        }

        if (search.ContentCategoryId.HasValue)
        {
            query = query.Where(v => v.ContentCategoryId == search.ContentCategoryId);
        }

        if (search.CoachProfileId.HasValue)
        {
            query = query.Where(v => v.CoachProfileId == search.CoachProfileId);
        }

        if (search.IsPremium.HasValue)
        {
            query = query.Where(v => v.IsPremium == search.IsPremium);
        }

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(v => v.Title.Contains(search.Search) || (v.Description != null && v.Description.Contains(search.Search)));
        }

        var unlocked = currentUser.IsAdmin || await Premium.IsPremiumAsync(db, currentUser.UserId);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(v => v.CreatedAt).Skip(search.Skip).Take(search.PageSize).Select(ToDto(unlocked)).ToListAsync();
        return new PagedResult<VideoGuideDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<VideoGuideDto> GetAsync(int id)
    {
        var unlocked = currentUser.IsAdmin || await Premium.IsPremiumAsync(db, currentUser.UserId);
        return await db.VideoGuides.AsNoTracking().Where(v => v.Id == id && (v.IsActive || currentUser.IsAdmin)).Select(ToDto(unlocked)).FirstOrDefaultAsync()
               ?? throw new NotFoundException(L.T($"Video guide not found."));
    }

    public async Task<VideoGuideDto> OpenAsync(int id)
    {
        var dto = await GetAsync(id);
        if (dto.IsLocked)
        {
            throw new ForbiddenException(L.T($"This video is available only with a Coachess Premium subscription."));
        }

        await db.VideoGuides.Where(v => v.Id == id).ExecuteUpdateAsync(s => s.SetProperty(v => v.ViewCount, v => v.ViewCount + 1));
        return dto;
    }

    public async Task<VideoGuideDto> CreateAsync(VideoGuideUpsertRequest request)
    {
        var entity = new VideoGuide { CreatedAt = DateTime.UtcNow };
        await ApplyAsync(entity, request);
        db.VideoGuides.Add(entity);
        await db.SaveChangesAsync();
        return await GetAsync(entity.Id);
    }

    public async Task<VideoGuideDto> UpdateAsync(int id, VideoGuideUpsertRequest request)
    {
        var entity = await db.VideoGuides.FirstOrDefaultAsync(v => v.Id == id) ?? throw new NotFoundException(L.T($"Video guide not found."));
        await ApplyAsync(entity, request);
        await db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task DeleteAsync(int id)
    {
        var entity = await db.VideoGuides.FirstOrDefaultAsync(v => v.Id == id) ?? throw new NotFoundException(L.T($"Video guide not found."));
        db.VideoGuides.Remove(entity);
        await db.SaveChangesAsync();
    }

    private async Task ApplyAsync(VideoGuide entity, VideoGuideUpsertRequest request)
    {
        if (!await db.ContentCategories.AnyAsync(c => c.Id == request.ContentCategoryId))
        {
            throw new ValidationAppException(nameof(request.ContentCategoryId), L.T($"The selected category does not exist."));
        }

        if (request.PuzzleThemeId.HasValue && !await db.PuzzleThemes.AnyAsync(t => t.Id == request.PuzzleThemeId))
        {
            throw new ValidationAppException(nameof(request.PuzzleThemeId), L.T($"The selected theme does not exist."));
        }

        if (request.CoachProfileId.HasValue && !await db.CoachProfiles.AnyAsync(c => c.Id == request.CoachProfileId && c.VerificationStatus == VerificationStatus.Approved))
        {
            throw new ValidationAppException(nameof(request.CoachProfileId), L.T($"The author must be a verified coach."));
        }

        if (request.ThumbnailFileId.HasValue && !await db.StoredFiles.AnyAsync(f => f.Id == request.ThumbnailFileId && f.Category == FileCategory.Thumbnail))
        {
            throw new ValidationAppException(nameof(request.ThumbnailFileId), L.T($"The selected image was not found."));
        }

        entity.Title = request.Title.Trim();
        entity.Description = request.Description?.Trim();
        entity.ContentCategoryId = request.ContentCategoryId;
        entity.CoachProfileId = request.CoachProfileId;
        entity.VideoUrl = request.VideoUrl.Trim();
        entity.DurationMinutes = request.DurationMinutes;
        entity.IsPremium = request.IsPremium;
        entity.PuzzleThemeId = request.PuzzleThemeId;
        entity.Phase = request.Phase;
        entity.IsActive = request.IsActive;
        entity.ThumbnailFileId = request.ThumbnailFileId ?? entity.ThumbnailFileId;
    }

    internal static Expression<Func<VideoGuide, VideoGuideDto>> ToDto(bool unlocked) => v => new VideoGuideDto
    {
        Id = v.Id,
        Title = v.Title,
        Description = v.Description,
        ContentCategoryId = v.ContentCategoryId,
        CategoryName = v.ContentCategory.Name,
        CoachProfileId = v.CoachProfileId,
        AuthorName = v.CoachProfile != null ? v.CoachProfile.User.FirstName + " " + v.CoachProfile.User.LastName : "Coachess",
        DurationMinutes = v.DurationMinutes,
        IsPremium = v.IsPremium,
        IsLocked = v.IsPremium && !unlocked,
        VideoUrl = v.IsPremium && !unlocked ? null : v.VideoUrl,
        ThumbnailFileId = v.ThumbnailFileId,
        PuzzleThemeId = v.PuzzleThemeId,
        PuzzleThemeName = v.PuzzleTheme != null ? v.PuzzleTheme.Name : null,
        Phase = v.Phase,
        IsActive = v.IsActive,
        ViewCount = v.ViewCount,
        CreatedAt = v.CreatedAt
    };
}

public interface ICourseService
{
    Task<PagedResult<CourseDto>> SearchAsync(CourseSearch search);
    Task<CourseDetailsDto> GetAsync(int id);
    Task<CourseDto> CreateAsync(CourseUpsertRequest request);
    Task<CourseDto> UpdateAsync(int id, CourseUpsertRequest request);
    Task DeleteAsync(int id);
    Task<CourseLessonDto> AddLessonAsync(int courseId, CourseLessonUpsertRequest request);
    Task<CourseLessonDto> UpdateLessonAsync(int lessonId, CourseLessonUpsertRequest request);
    Task DeleteLessonAsync(int lessonId);
    Task<CourseLessonDto> CompleteLessonAsync(int lessonId);
}

public sealed class CourseService(CoachessDbContext db, ICurrentUserService currentUser) : ICourseService
{
    public async Task<PagedResult<CourseDto>> SearchAsync(CourseSearch search)
    {
        var query = db.Courses.AsNoTracking();
        if (!(search.IncludeInactive && currentUser.IsAdmin))
        {
            query = query.Where(c => c.IsActive);
        }

        if (search.ContentCategoryId.HasValue)
        {
            query = query.Where(c => c.ContentCategoryId == search.ContentCategoryId);
        }

        if (search.Level.HasValue)
        {
            query = query.Where(c => c.Level == search.Level);
        }

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(c => c.Title.Contains(search.Search) || (c.Description != null && c.Description.Contains(search.Search)));
        }

        var unlocked = currentUser.IsAdmin || await Premium.IsPremiumAsync(db, currentUser.UserId);
        var total = await query.CountAsync();
        var items = await query.OrderBy(c => c.Level).ThenBy(c => c.Title).Skip(search.Skip).Take(search.PageSize)
            .Select(ToDto(unlocked, currentUser.UserId)).ToListAsync();
        return new PagedResult<CourseDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<CourseDetailsDto> GetAsync(int id)
    {
        var userId = currentUser.UserId;
        var unlocked = currentUser.IsAdmin || await Premium.IsPremiumAsync(db, userId);
        var course = await db.Courses.AsNoTracking().Where(c => c.Id == id && (c.IsActive || currentUser.IsAdmin)).Select(ToDto(unlocked, userId)).FirstOrDefaultAsync()
                     ?? throw new NotFoundException(L.T($"Course not found."));
        var lessons = await db.CourseLessons.AsNoTracking().Where(l => l.CourseId == id).OrderBy(l => l.OrderNo)
            .Select(l => new CourseLessonDto
            {
                Id = l.Id,
                OrderNo = l.OrderNo,
                Title = l.Title,
                Content = course.IsLocked && l.OrderNo > 1 ? null : l.Content,
                Fen = course.IsLocked && l.OrderNo > 1 ? null : l.Fen,
                IsCompleted = l.Progresses.Any(p => p.UserId == userId)
            }).ToListAsync();
        return new CourseDetailsDto
        {
            Id = course.Id, Title = course.Title, Description = course.Description, ContentCategoryId = course.ContentCategoryId, CategoryName = course.CategoryName,
            Level = course.Level, IsPremium = course.IsPremium, IsLocked = course.IsLocked, AuthorName = course.AuthorName, ImageFileId = course.ImageFileId,
            LessonCount = course.LessonCount, CompletedLessons = course.CompletedLessons, PuzzleThemeId = course.PuzzleThemeId, Phase = course.Phase,
            IsActive = course.IsActive, Lessons = lessons
        };
    }

    public async Task<CourseDto> CreateAsync(CourseUpsertRequest request)
    {
        var entity = new Course { CreatedAt = DateTime.UtcNow };
        await ApplyAsync(entity, request);
        db.Courses.Add(entity);
        await db.SaveChangesAsync();
        return await GetAsync(entity.Id);
    }

    public async Task<CourseDto> UpdateAsync(int id, CourseUpsertRequest request)
    {
        var entity = await db.Courses.FirstOrDefaultAsync(c => c.Id == id) ?? throw new NotFoundException(L.T($"Course not found."));
        await ApplyAsync(entity, request);
        await db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task DeleteAsync(int id)
    {
        var entity = await db.Courses.FirstOrDefaultAsync(c => c.Id == id) ?? throw new NotFoundException(L.T($"Course not found."));
        if (await db.LessonProgresses.AnyAsync(p => p.CourseLesson.CourseId == id))
        {
            throw new ConflictException(L.T($"The course has recorded user progress and cannot be deleted. Deactivate it instead."));
        }

        db.Courses.Remove(entity);
        await db.SaveChangesAsync();
    }

    public async Task<CourseLessonDto> AddLessonAsync(int courseId, CourseLessonUpsertRequest request)
    {
        if (!await db.Courses.AnyAsync(c => c.Id == courseId))
        {
            throw new NotFoundException(L.T($"Course not found."));
        }

        if (await db.CourseLessons.AnyAsync(l => l.CourseId == courseId && l.OrderNo == request.OrderNo))
        {
            throw new ValidationAppException(nameof(request.OrderNo), L.T($"A lesson with this number already exists in the course."));
        }

        var lesson = new CourseLesson { CourseId = courseId, OrderNo = request.OrderNo, Title = request.Title.Trim(), Content = request.Content.Trim(), Fen = request.Fen?.Trim() };
        db.CourseLessons.Add(lesson);
        await db.SaveChangesAsync();
        return new CourseLessonDto { Id = lesson.Id, OrderNo = lesson.OrderNo, Title = lesson.Title, Content = lesson.Content, Fen = lesson.Fen };
    }

    public async Task<CourseLessonDto> UpdateLessonAsync(int lessonId, CourseLessonUpsertRequest request)
    {
        var lesson = await db.CourseLessons.FirstOrDefaultAsync(l => l.Id == lessonId) ?? throw new NotFoundException(L.T($"Lesson not found."));
        if (await db.CourseLessons.AnyAsync(l => l.CourseId == lesson.CourseId && l.OrderNo == request.OrderNo && l.Id != lessonId))
        {
            throw new ValidationAppException(nameof(request.OrderNo), L.T($"A lesson with this number already exists in the course."));
        }

        lesson.OrderNo = request.OrderNo;
        lesson.Title = request.Title.Trim();
        lesson.Content = request.Content.Trim();
        lesson.Fen = request.Fen?.Trim();
        await db.SaveChangesAsync();
        return new CourseLessonDto { Id = lesson.Id, OrderNo = lesson.OrderNo, Title = lesson.Title, Content = lesson.Content, Fen = lesson.Fen };
    }

    public async Task DeleteLessonAsync(int lessonId)
    {
        var lesson = await db.CourseLessons.FirstOrDefaultAsync(l => l.Id == lessonId) ?? throw new NotFoundException(L.T($"Lesson not found."));
        db.CourseLessons.Remove(lesson);
        await db.SaveChangesAsync();
    }

    public async Task<CourseLessonDto> CompleteLessonAsync(int lessonId)
    {
        var userId = currentUser.UserId;
        var lesson = await db.CourseLessons.AsNoTracking().Where(l => l.Id == lessonId && l.Course.IsActive)
                         .Select(l => new { l.Id, l.OrderNo, l.Title, l.Content, l.Fen, l.Course.IsPremium }).FirstOrDefaultAsync()
                     ?? throw new NotFoundException(L.T($"Lesson not found."));
        if (lesson.IsPremium && lesson.OrderNo > 1 && !await Premium.IsPremiumAsync(db, userId))
        {
            throw new ForbiddenException(L.T($"This lesson is available with a Coachess Premium subscription."));
        }

        if (!await db.LessonProgresses.AnyAsync(p => p.UserId == userId && p.CourseLessonId == lessonId))
        {
            db.LessonProgresses.Add(new LessonProgress { UserId = userId, CourseLessonId = lessonId, CompletedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }

        return new CourseLessonDto { Id = lesson.Id, OrderNo = lesson.OrderNo, Title = lesson.Title, Content = lesson.Content, Fen = lesson.Fen, IsCompleted = true };
    }

    private async Task ApplyAsync(Course entity, CourseUpsertRequest request)
    {
        if (!await db.ContentCategories.AnyAsync(c => c.Id == request.ContentCategoryId))
        {
            throw new ValidationAppException(nameof(request.ContentCategoryId), L.T($"The selected category does not exist."));
        }

        if (request.PuzzleThemeId.HasValue && !await db.PuzzleThemes.AnyAsync(t => t.Id == request.PuzzleThemeId))
        {
            throw new ValidationAppException(nameof(request.PuzzleThemeId), L.T($"The selected theme does not exist."));
        }

        if (request.ImageFileId.HasValue && !await db.StoredFiles.AnyAsync(f => f.Id == request.ImageFileId && f.Category == FileCategory.CourseImage))
        {
            throw new ValidationAppException(nameof(request.ImageFileId), L.T($"The selected image was not found."));
        }

        entity.Title = request.Title.Trim();
        entity.Description = request.Description?.Trim();
        entity.ContentCategoryId = request.ContentCategoryId;
        entity.Level = request.Level;
        entity.IsPremium = request.IsPremium;
        entity.CoachProfileId = request.CoachProfileId;
        entity.PuzzleThemeId = request.PuzzleThemeId;
        entity.Phase = request.Phase;
        entity.IsActive = request.IsActive;
        entity.ImageFileId = request.ImageFileId ?? entity.ImageFileId;
    }

    internal static Expression<Func<Course, CourseDto>> ToDto(bool unlocked, int userId) => c => new CourseDto
    {
        Id = c.Id,
        Title = c.Title,
        Description = c.Description,
        ContentCategoryId = c.ContentCategoryId,
        CategoryName = c.ContentCategory.Name,
        Level = c.Level,
        IsPremium = c.IsPremium,
        IsLocked = c.IsPremium && !unlocked,
        AuthorName = c.CoachProfile != null ? c.CoachProfile.User.FirstName + " " + c.CoachProfile.User.LastName : "Coachess",
        ImageFileId = c.ImageFileId,
        LessonCount = c.Lessons.Count,
        CompletedLessons = c.Lessons.Count(l => l.Progresses.Any(p => p.UserId == userId)),
        PuzzleThemeId = c.PuzzleThemeId,
        Phase = c.Phase,
        IsActive = c.IsActive
    };
}
