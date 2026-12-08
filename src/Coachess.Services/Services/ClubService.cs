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

public interface IClubService
{
    Task<PagedResult<ClubDto>> SearchAsync(ClubSearch search);
    Task<ClubDto> GetAsync(int id);
    Task<ClubDto> CreateAsync(ClubUpsertRequest request);
    Task<ClubDto> UpdateAsync(int id, ClubUpsertRequest request);
    Task<ClubDto> JoinAsync(int id, JoinClubRequest request);
    Task<ClubDto> JoinByCodeAsync(string inviteCode);
    Task LeaveAsync(int id);
    Task<PagedResult<ClubMemberDto>> GetLeaderboardAsync(int id, BaseSearch search);
    Task<PagedResult<ClubPostDto>> GetPostsAsync(int id, BaseSearch search);
    Task<ClubPostDto> CreatePostAsync(int id, ClubPostUpsertRequest request);
    Task DeletePostAsync(int postId);
    Task<PagedResult<CommentDto>> GetCommentsAsync(int postId, BaseSearch search);
    Task<CommentDto> AddCommentAsync(int postId, CreateCommentRequest request);
    Task<PagedResult<ClubEventDto>> GetEventsAsync(int id, BaseSearch search);
    Task<ClubEventDto> CreateEventAsync(int id, ClubEventUpsertRequest request);
    Task<ClubEventDto> RegisterForEventAsync(int eventId);
    Task<ClubEventDto> UnregisterFromEventAsync(int eventId);
}

public sealed class ClubService(CoachessDbContext db, ICurrentUserService currentUser, IMessagePublisher publisher) : IClubService
{
    public async Task<PagedResult<ClubDto>> SearchAsync(ClubSearch search)
    {
        var userId = currentUser.UserId;
        var query = db.Clubs.AsNoTracking().Where(c => c.IsActive);
        if (search.MineOnly)
        {
            query = query.Where(c => c.Memberships.Any(m => m.UserId == userId));
        }

        if (search.CountryId.HasValue)
        {
            query = query.Where(c => c.CountryId == search.CountryId);
        }

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(c => c.Name.Contains(search.Search) || (c.Description != null && c.Description.Contains(search.Search)));
        }

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(c => c.Memberships.Count).Skip(search.Skip).Take(search.PageSize).Select(ToDto(userId)).ToListAsync();
        return new PagedResult<ClubDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<ClubDto> GetAsync(int id) =>
        await db.Clubs.AsNoTracking().Where(c => c.Id == id && c.IsActive).Select(ToDto(currentUser.UserId)).FirstOrDefaultAsync()
        ?? throw new NotFoundException(L.T($"Club not found."));

    public async Task<ClubDto> CreateAsync(ClubUpsertRequest request)
    {
        await ValidateAsync(request, null);
        var userId = currentUser.UserId;
        var club = new Club
        {
            Name = request.Name.Trim(),
            Description = request.Description?.Trim(),
            CountryId = request.CountryId,
            LogoFileId = request.LogoFileId,
            OwnerUserId = userId,
            InviteCode = await UniqueInviteCodeAsync(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            Memberships = [new ClubMembership { UserId = userId, Role = ClubRole.Admin, JoinedAt = DateTime.UtcNow }]
        };
        db.Clubs.Add(club);
        await db.SaveChangesAsync();
        return await GetAsync(club.Id);
    }

    public async Task<ClubDto> UpdateAsync(int id, ClubUpsertRequest request)
    {
        var club = await db.Clubs.FirstOrDefaultAsync(c => c.Id == id) ?? throw new NotFoundException(L.T($"Club not found."));
        await EnsureClubAdminAsync(id);
        await ValidateAsync(request, id);
        club.Name = request.Name.Trim();
        club.Description = request.Description?.Trim();
        club.CountryId = request.CountryId;
        club.LogoFileId = request.LogoFileId ?? club.LogoFileId;
        await db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task<ClubDto> JoinAsync(int id, JoinClubRequest request)
    {
        var club = await db.Clubs.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.IsActive) ?? throw new NotFoundException(L.T($"Club not found."));
        return await AddMemberAsync(club.Id);
    }

    public async Task<ClubDto> JoinByCodeAsync(string inviteCode)
    {
        var code = inviteCode.Trim().ToUpperInvariant();
        var clubId = await db.Clubs.Where(c => c.InviteCode == code && c.IsActive).Select(c => (int?)c.Id).FirstOrDefaultAsync()
                     ?? throw new ValidationAppException("InviteCode", L.T($"The invite code is not valid."));
        return await AddMemberAsync(clubId);
    }

    public async Task LeaveAsync(int id)
    {
        var userId = currentUser.UserId;
        var membership = await db.ClubMemberships.Include(m => m.Club).FirstOrDefaultAsync(m => m.ClubId == id && m.UserId == userId)
                         ?? throw new NotFoundException(L.T($"You are not a member of this club."));
        if (membership.Club.OwnerUserId == userId)
        {
            throw new BusinessException(L.T($"The founder cannot leave the club. Transfer ownership or contact the administrator."));
        }

        db.ClubMemberships.Remove(membership);
        await db.SaveChangesAsync();
    }

    public async Task<PagedResult<ClubMemberDto>> GetLeaderboardAsync(int id, BaseSearch search)
    {
        var userId = currentUser.UserId;
        var onlineSince = DateTime.UtcNow - Projections.OnlineWindow;
        var query = db.ClubMemberships.AsNoTracking().Where(m => m.ClubId == id);
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(m => m.User.Username.Contains(search.Search) || (m.User.FirstName + " " + m.User.LastName).Contains(search.Search));
        }

        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(m => m.User.Rating).ThenBy(m => m.User.Username).Skip(search.Skip).Take(search.PageSize)
            .Select(m => new
            {
                m.Role,
                m.JoinedAt,
                Title = m.User.CoachProfile != null && m.User.CoachProfile.VerificationStatus == VerificationStatus.Approved && m.User.CoachProfile.FideTitle != null ? m.User.CoachProfile.FideTitle.Code : null,
                User = new PublicUserDto
                {
                    Id = m.User.Id, Username = m.User.Username, FullName = m.User.FirstName + " " + m.User.LastName, Rating = m.User.Rating,
                    ProfileImageId = m.User.ProfileImageId, CountryName = m.User.Country != null ? m.User.Country.Name : null, IsOnline = m.User.LastSeenAt >= onlineSince
                }
            }).ToListAsync();
        var items = rows.Select((r, i) => new ClubMemberDto
        {
            Position = search.Skip + i + 1, User = r.User, FideTitleCode = r.Title, Role = r.Role, IsMe = r.User.Id == userId, JoinedAt = r.JoinedAt
        }).ToList();
        return new PagedResult<ClubMemberDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<PagedResult<ClubPostDto>> GetPostsAsync(int id, BaseSearch search)
    {
        await EnsureClubExistsAsync(id);
        var query = db.ClubPosts.AsNoTracking().Where(p => p.ClubId == id);
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(p => p.Title.Contains(search.Search) || p.Content.Contains(search.Search));
        }

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(p => p.CreatedAt).Skip(search.Skip).Take(search.PageSize).Select(PostToDto).ToListAsync();
        return new PagedResult<ClubPostDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<ClubPostDto> CreatePostAsync(int id, ClubPostUpsertRequest request)
    {
        await EnsureClubAdminAsync(id);
        if (request.ImageFileId.HasValue && !await db.StoredFiles.AnyAsync(f => f.Id == request.ImageFileId && f.Category == FileCategory.PostImage && f.OwnerUserId == currentUser.UserId))
        {
            throw new ValidationAppException(nameof(request.ImageFileId), L.T($"Image not found."));
        }

        var post = new ClubPost { ClubId = id, AuthorUserId = currentUser.UserId, Title = request.Title.Trim(), Content = request.Content.Trim(), ImageFileId = request.ImageFileId, CreatedAt = DateTime.UtcNow };
        db.ClubPosts.Add(post);
        await db.SaveChangesAsync();
        var members = await db.ClubMemberships.Where(m => m.ClubId == id && m.UserId != currentUser.UserId).Select(m => m.UserId).Take(500).ToListAsync();
        var clubName = await db.Clubs.Where(c => c.Id == id).Select(c => c.Name).SingleAsync();
        foreach (var memberId in members)
        {
            await publisher.NotifyAsync(memberId, $"New post – {clubName}", $"{post.Title}", NotificationType.Club);
        }

        return await db.ClubPosts.AsNoTracking().Where(p => p.Id == post.Id).Select(PostToDto).SingleAsync();
    }

    public async Task DeletePostAsync(int postId)
    {
        var post = await db.ClubPosts.FirstOrDefaultAsync(p => p.Id == postId) ?? throw new NotFoundException(L.T($"Post not found."));
        await EnsureClubAdminAsync(post.ClubId);
        db.ClubPosts.Remove(post);
        await db.SaveChangesAsync();
    }

    public async Task<PagedResult<CommentDto>> GetCommentsAsync(int postId, BaseSearch search)
    {
        var userId = currentUser.UserId;
        var query = db.ClubPostComments.AsNoTracking().Where(c => c.ClubPostId == postId);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(c => c.CreatedAt).Skip(search.Skip).Take(search.PageSize).Select(c => new CommentDto
        {
            Id = c.Id, AuthorName = c.AuthorUser.FirstName + " " + c.AuthorUser.LastName, AuthorImageId = c.AuthorUser.ProfileImageId,
            Content = c.Content, CreatedAt = c.CreatedAt, IsMine = c.AuthorUserId == userId
        }).ToListAsync();
        return new PagedResult<CommentDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<CommentDto> AddCommentAsync(int postId, CreateCommentRequest request)
    {
        var post = await db.ClubPosts.AsNoTracking().Where(p => p.Id == postId).Select(p => new { p.ClubId, p.AuthorUserId, p.Title }).FirstOrDefaultAsync()
                   ?? throw new NotFoundException(L.T($"Post not found."));
        await EnsureMemberAsync(post.ClubId);
        var comment = new ClubPostComment { ClubPostId = postId, AuthorUserId = currentUser.UserId, Content = request.Content.Trim(), CreatedAt = DateTime.UtcNow };
        db.ClubPostComments.Add(comment);
        await db.SaveChangesAsync();
        if (post.AuthorUserId != currentUser.UserId)
        {
            await publisher.NotifyAsync(post.AuthorUserId, $"New comment", $"New reaction to the post '{post.Title}'.", NotificationType.Club);
        }

        return await db.ClubPostComments.AsNoTracking().Where(c => c.Id == comment.Id).Select(c => new CommentDto
        {
            Id = c.Id, AuthorName = c.AuthorUser.FirstName + " " + c.AuthorUser.LastName, AuthorImageId = c.AuthorUser.ProfileImageId,
            Content = c.Content, CreatedAt = c.CreatedAt, IsMine = true
        }).SingleAsync();
    }

    public async Task<PagedResult<ClubEventDto>> GetEventsAsync(int id, BaseSearch search)
    {
        await EnsureClubExistsAsync(id);
        var userId = currentUser.UserId;
        var from = DateTime.UtcNow.AddDays(-1);
        var query = db.ClubEvents.AsNoTracking().Where(e => e.ClubId == id && e.StartsAt >= from);
        var total = await query.CountAsync();
        var items = await query.OrderBy(e => e.StartsAt).Skip(search.Skip).Take(search.PageSize).Select(EventToDto(userId)).ToListAsync();
        return new PagedResult<ClubEventDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<ClubEventDto> CreateEventAsync(int id, ClubEventUpsertRequest request)
    {
        await EnsureClubAdminAsync(id);
        var startsAt = DateTime.SpecifyKind(request.StartsAt, DateTimeKind.Utc);
        if (startsAt <= DateTime.UtcNow)
        {
            throw new ValidationAppException(nameof(request.StartsAt), L.T($"The event must be in the future."));
        }

        var clubEvent = new ClubEvent
        {
            ClubId = id, Title = request.Title.Trim(), Description = request.Description?.Trim(), StartsAt = startsAt, Location = request.Location?.Trim(),
            Capacity = request.Capacity, CreatedByUserId = currentUser.UserId, CreatedAt = DateTime.UtcNow
        };
        db.ClubEvents.Add(clubEvent);
        await db.SaveChangesAsync();
        return await db.ClubEvents.AsNoTracking().Where(e => e.Id == clubEvent.Id).Select(EventToDto(currentUser.UserId)).SingleAsync();
    }

    public async Task<ClubEventDto> RegisterForEventAsync(int eventId)
    {
        var userId = currentUser.UserId;
        var clubEvent = await db.ClubEvents.AsNoTracking().Where(e => e.Id == eventId)
                            .Select(e => new { e.ClubId, e.Capacity, e.StartsAt, e.Title, Count = e.Registrations.Count }).FirstOrDefaultAsync()
                        ?? throw new NotFoundException(L.T($"Event not found."));
        await EnsureMemberAsync(clubEvent.ClubId);
        if (clubEvent.StartsAt <= DateTime.UtcNow)
        {
            throw new BusinessException(L.T($"Registrations for this event are closed."));
        }

        if (await db.ClubEventRegistrations.AnyAsync(r => r.ClubEventId == eventId && r.UserId == userId))
        {
            throw new ConflictException(L.T($"You are already registered for this event."));
        }

        if (clubEvent.Capacity.HasValue && clubEvent.Count >= clubEvent.Capacity)
        {
            throw new ConflictException(L.T($"The event is full."));
        }

        db.ClubEventRegistrations.Add(new ClubEventRegistration { ClubEventId = eventId, UserId = userId, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        await publisher.NotifyAsync(userId, $"Event registration", $"You are registered for '{clubEvent.Title}' ({clubEvent.StartsAt:dd.MM.yyyy HH:mm} UTC).", NotificationType.Club);
        return await db.ClubEvents.AsNoTracking().Where(e => e.Id == eventId).Select(EventToDto(userId)).SingleAsync();
    }

    public async Task<ClubEventDto> UnregisterFromEventAsync(int eventId)
    {
        var userId = currentUser.UserId;
        var deleted = await db.ClubEventRegistrations.Where(r => r.ClubEventId == eventId && r.UserId == userId).ExecuteDeleteAsync();
        if (deleted == 0)
        {
            throw new NotFoundException(L.T($"You are not registered for this event."));
        }

        return await db.ClubEvents.AsNoTracking().Where(e => e.Id == eventId).Select(EventToDto(userId)).SingleAsync();
    }

    private async Task<ClubDto> AddMemberAsync(int clubId)
    {
        var userId = currentUser.UserId;
        if (await db.ClubMemberships.AnyAsync(m => m.ClubId == clubId && m.UserId == userId))
        {
            throw new ConflictException(L.T($"You are already a member of this club."));
        }

        db.ClubMemberships.Add(new ClubMembership { ClubId = clubId, UserId = userId, Role = ClubRole.Member, JoinedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        var club = await db.Clubs.Where(c => c.Id == clubId).Select(c => new { c.Name, c.OwnerUserId }).SingleAsync();
        await publisher.NotifyAsync(club.OwnerUserId, $"New club member", $"A new member joined the club '{club.Name}'.", NotificationType.Club);
        return await GetAsync(clubId);
    }

    private async Task ValidateAsync(ClubUpsertRequest request, int? id)
    {
        if (await db.Clubs.AnyAsync(c => c.Name == request.Name.Trim() && c.Id != id))
        {
            throw new ValidationAppException(nameof(request.Name), L.T($"A club with this name already exists."));
        }

        if (!await db.Countries.AnyAsync(c => c.Id == request.CountryId))
        {
            throw new ValidationAppException(nameof(request.CountryId), L.T($"The selected country does not exist."));
        }

        if (request.LogoFileId.HasValue && !await db.StoredFiles.AnyAsync(f => f.Id == request.LogoFileId && f.Category == FileCategory.ClubLogo && f.OwnerUserId == currentUser.UserId))
        {
            throw new ValidationAppException(nameof(request.LogoFileId), L.T($"Logo not found."));
        }
    }

    private async Task<string> UniqueInviteCodeAsync()
    {
        while (true)
        {
            var code = SecureCodes.AlphanumericCode(8);
            if (!await db.Clubs.AnyAsync(c => c.InviteCode == code))
            {
                return code;
            }
        }
    }

    private async Task EnsureClubExistsAsync(int id)
    {
        if (!await db.Clubs.AnyAsync(c => c.Id == id && c.IsActive))
        {
            throw new NotFoundException(L.T($"Club not found."));
        }
    }

    private async Task EnsureMemberAsync(int clubId)
    {
        if (!currentUser.IsAdmin && !await db.ClubMemberships.AnyAsync(m => m.ClubId == clubId && m.UserId == currentUser.UserId))
        {
            throw new ForbiddenException(L.T($"This action is available only to club members."));
        }
    }

    private async Task EnsureClubAdminAsync(int clubId)
    {
        if (!currentUser.IsAdmin && !await db.ClubMemberships.AnyAsync(m => m.ClubId == clubId && m.UserId == currentUser.UserId && m.Role == ClubRole.Admin))
        {
            throw new ForbiddenException(L.T($"Only a club administrator can do this."));
        }
    }

    private static Expression<Func<Club, ClubDto>> ToDto(int userId)
    {
        var onlineSince = DateTime.UtcNow - Projections.OnlineWindow;
        return c => new ClubDto
        {
            Id = c.Id,
            Name = c.Name,
            Description = c.Description,
            CountryId = c.CountryId,
            CountryName = c.Country.Name,
            LogoFileId = c.LogoFileId,
            MemberCount = c.Memberships.Count,
            OnlineMembers = c.Memberships.Count(m => m.User.LastSeenAt >= onlineSince),
            IsMember = c.Memberships.Any(m => m.UserId == userId),
            MyRole = c.Memberships.Where(m => m.UserId == userId).Select(m => (ClubRole?)m.Role).FirstOrDefault(),
            InviteCode = c.Memberships.Any(m => m.UserId == userId) ? c.InviteCode : null,
            OwnerName = c.OwnerUser.FirstName + " " + c.OwnerUser.LastName,
            CreatedAt = c.CreatedAt
        };
    }

    private static readonly Expression<Func<ClubPost, ClubPostDto>> PostToDto = p => new ClubPostDto
    {
        Id = p.Id,
        Title = p.Title,
        Content = p.Content,
        ImageFileId = p.ImageFileId,
        AuthorName = p.AuthorUser.FirstName + " " + p.AuthorUser.LastName,
        CreatedAt = p.CreatedAt,
        CommentCount = p.Comments.Count
    };

    private static Expression<Func<ClubEvent, ClubEventDto>> EventToDto(int userId) => e => new ClubEventDto
    {
        Id = e.Id,
        Title = e.Title,
        Description = e.Description,
        StartsAt = e.StartsAt,
        Location = e.Location,
        Capacity = e.Capacity,
        RegisteredCount = e.Registrations.Count,
        IsRegistered = e.Registrations.Any(r => r.UserId == userId)
    };
}
