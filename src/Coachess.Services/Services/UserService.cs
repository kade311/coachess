using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Model.Enums;
using Coachess.Model.Exceptions;
using Coachess.Model.Localization;
using Coachess.Services.Database.Entities;
using Coachess.Services.Database;
using Coachess.Services.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Coachess.Services.Services;

public interface IUserService
{
    Task<UserDto> GetMeAsync();
    Task<UserDto> UpdateMeAsync(UpdateProfileRequest request);
    Task<UserDto> SetProfileImageAsync(int fileId);
    Task<PagedResult<UserDto>> SearchAsync(UserSearch search);
    Task<UserDto> GetByIdAsync(int id);
    Task<UserDto> AdminUpdateAsync(int id, AdminUpdateUserRequest request);
    Task TouchLastSeenAsync(int userId);
}

public sealed class UserService(
    CoachessDbContext db,
    ICurrentUserService currentUser,
    IPasswordHasher hasher,
    IMemoryCache cache) : IUserService
{
    public Task<UserDto> GetMeAsync() => GetByIdAsync(currentUser.UserId);

    public async Task<UserDto> UpdateMeAsync(UpdateProfileRequest request)
    {
        var user = await db.Users.FirstAsync(u => u.Id == currentUser.UserId);
        await ApplyProfileAsync(user, request);
        await db.SaveChangesAsync();
        return await GetByIdAsync(user.Id);
    }

    public async Task<UserDto> SetProfileImageAsync(int fileId)
    {
        var file = await db.StoredFiles.FirstOrDefaultAsync(f => f.Id == fileId && f.OwnerUserId == currentUser.UserId && f.Category == FileCategory.Avatar)
                   ?? throw new NotFoundException(L.T($"Image not found."));
        var user = await db.Users.FirstAsync(u => u.Id == currentUser.UserId);
        user.ProfileImageId = file.Id;
        await db.SaveChangesAsync();
        return await GetByIdAsync(user.Id);
    }

    public async Task<PagedResult<UserDto>> SearchAsync(UserSearch search)
    {
        var query = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            var term = search.Search.Trim();
            query = query.Where(u => u.Username.Contains(term) || u.Email.Contains(term) || (u.FirstName + " " + u.LastName).Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(search.Role))
        {
            query = query.Where(u => u.UserRoles.Any(r => r.Role.Name == search.Role));
        }

        if (search.IsActive.HasValue)
        {
            query = query.Where(u => u.IsActive == search.IsActive);
        }

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(u => u.CreatedAt).Skip(search.Skip).Take(search.PageSize)
            .Select(Projections.UserToDto(DateTime.UtcNow)).ToListAsync();
        return new PagedResult<UserDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<UserDto> GetByIdAsync(int id) =>
        await db.Users.AsNoTracking().Where(u => u.Id == id).Select(Projections.UserToDto(DateTime.UtcNow)).FirstOrDefaultAsync()
        ?? throw new NotFoundException(L.T($"User not found."));

    public async Task<UserDto> AdminUpdateAsync(int id, AdminUpdateUserRequest request)
    {
        var user = await db.Users.Include(u => u.UserRoles).FirstOrDefaultAsync(u => u.Id == id)
                   ?? throw new NotFoundException(L.T($"User not found."));
        if (id == currentUser.UserId && (!request.IsActive || !request.Roles.Contains(Roles.Admin)))
        {
            throw new BusinessException(L.T($"You cannot deactivate your own account or remove your own administrator role."));
        }

        var unknown = request.Roles.Except(Roles.All).ToList();
        if (unknown.Count > 0)
        {
            throw new ValidationAppException(nameof(request.Roles), L.T($"Unknown roles: {string.Join(", ", unknown)}."));
        }

        await ApplyProfileAsync(user, request);
        user.IsActive = request.IsActive;
        if (!string.IsNullOrEmpty(request.NewPassword))
        {
            user.PasswordHash = hasher.Hash(request.NewPassword);
        }

        var roleIds = await db.Roles.Where(r => request.Roles.Contains(r.Name)).Select(r => r.Id).ToListAsync();
        user.UserRoles = user.UserRoles.Where(r => roleIds.Contains(r.RoleId)).ToList();
        foreach (var roleId in roleIds.Where(r => user.UserRoles.All(ur => ur.RoleId != r)))
        {
            user.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = roleId });
        }

        await db.SaveChangesAsync();
        return await GetByIdAsync(user.Id);
    }

    public async Task TouchLastSeenAsync(int userId)
    {
        var key = "lastseen:" + userId;
        if (cache.TryGetValue(key, out _))
        {
            return;
        }

        cache.Set(key, true, TimeSpan.FromSeconds(45));
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSeenAt, DateTime.UtcNow));
    }

    private async Task ApplyProfileAsync(User user, UpdateProfileRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email && u.Id != user.Id))
        {
            throw new ValidationAppException(nameof(request.Email), L.T($"This e-mail address is already in use."));
        }

        if (!await db.Countries.AnyAsync(c => c.Id == request.CountryId))
        {
            throw new ValidationAppException(nameof(request.CountryId), L.T($"The selected country does not exist."));
        }

        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        user.Email = email;
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        user.CountryId = request.CountryId;
        user.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();
    }
}

public interface IFileService
{
    Task<FileUploadResultDto> UploadAsync(byte[] data, string fileName, string contentType, FileCategory category);
    Task<(byte[] Data, string ContentType, string FileName)> GetAsync(int id);
}

public sealed class FileService(CoachessDbContext db, ICurrentUserService currentUser) : IFileService
{
    public async Task<FileUploadResultDto> UploadAsync(byte[] data, string fileName, string contentType, FileCategory category)
    {
        var allowed = category == FileCategory.CoachDocument ? FileValidation.DocumentTypes : FileValidation.ImageTypes;
        FileValidation.Validate(data, contentType, allowed);
        if (category is FileCategory.Thumbnail or FileCategory.CourseImage or FileCategory.TournamentImage && !currentUser.IsAdmin && !currentUser.IsInRole(Roles.Coach))
        {
            throw new ForbiddenException(L.T($"You are not allowed to upload this kind of image."));
        }

        var file = new StoredFile
        {
            FileName = Path.GetFileName(fileName),
            ContentType = contentType.ToLowerInvariant(),
            SizeBytes = data.Length,
            Data = data,
            Category = category,
            OwnerUserId = currentUser.UserId,
            CreatedAt = DateTime.UtcNow
        };
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync();
        return new FileUploadResultDto { Id = file.Id, FileName = file.FileName, ContentType = file.ContentType, SizeBytes = file.SizeBytes };
    }

    public async Task<(byte[] Data, string ContentType, string FileName)> GetAsync(int id)
    {
        var meta = await db.StoredFiles.AsNoTracking().Where(f => f.Id == id)
            .Select(f => new { f.Category, f.OwnerUserId }).FirstOrDefaultAsync()
                   ?? throw new NotFoundException(L.T($"File not found."));
        if (meta.Category == FileCategory.CoachDocument && !currentUser.IsAdmin && meta.OwnerUserId != currentUser.UserId)
        {
            throw new ForbiddenException(L.T($"You are not allowed to access this document."));
        }

        var file = await db.StoredFiles.AsNoTracking().Where(f => f.Id == id)
            .Select(f => new { f.Data, f.ContentType, f.FileName }).SingleAsync();
        return (file.Data, file.ContentType, file.FileName);
    }
}

public interface INotificationService
{
    Task<PagedResult<NotificationDto>> GetMineAsync(NotificationSearch search);
    Task<int> UnreadCountAsync();
    Task MarkReadAsync(int id);
    Task MarkAllReadAsync();
}

public sealed class NotificationService(CoachessDbContext db, ICurrentUserService currentUser) : INotificationService
{
    public async Task<PagedResult<NotificationDto>> GetMineAsync(NotificationSearch search)
    {
        var query = db.Notifications.AsNoTracking().Where(n => n.UserId == currentUser.UserId);
        if (search.IsRead.HasValue)
        {
            query = query.Where(n => n.IsRead == search.IsRead);
        }

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(n => n.Title.Contains(search.Search) || n.Message.Contains(search.Search)
                                     || (n.TitleBs != null && n.TitleBs.Contains(search.Search))
                                     || (n.MessageBs != null && n.MessageBs.Contains(search.Search)));
        }

        var bosnian = L.IsBosnian(L.Current);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(n => n.CreatedAt).Skip(search.Skip).Take(search.PageSize)
            .Select(n => new NotificationDto
            {
                Id = n.Id,
                Title = bosnian && n.TitleBs != null ? n.TitleBs : n.Title,
                Message = bosnian && n.MessageBs != null ? n.MessageBs : n.Message,
                Type = n.Type,
                IsRead = n.IsRead,
                CreatedAt = n.CreatedAt
            })
            .ToListAsync();
        return new PagedResult<NotificationDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public Task<int> UnreadCountAsync() => db.Notifications.CountAsync(n => n.UserId == currentUser.UserId && !n.IsRead);

    public async Task MarkReadAsync(int id)
    {
        var updated = await db.Notifications.Where(n => n.Id == id && n.UserId == currentUser.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true).SetProperty(n => n.ReadAt, DateTime.UtcNow));
        if (updated == 0)
        {
            throw new NotFoundException(L.T($"Notification not found."));
        }
    }

    public Task MarkAllReadAsync() =>
        db.Notifications.Where(n => n.UserId == currentUser.UserId && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true).SetProperty(n => n.ReadAt, DateTime.UtcNow));
}
