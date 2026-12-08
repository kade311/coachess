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

public static class Activity
{
    public static async Task<Dictionary<int, string>> CurrentAsync(CoachessDbContext db, IReadOnlyCollection<int> userIds)
    {
        var playing = await db.Games.AsNoTracking().Where(g => g.Status == GameStatus.InProgress && !g.IsVsComputer
                                                               && ((g.WhiteUserId != null && userIds.Contains(g.WhiteUserId.Value)) || (g.BlackUserId != null && userIds.Contains(g.BlackUserId.Value))))
            .Select(g => new { g.WhiteUserId, g.BlackUserId, g.TimeControl.Name }).ToListAsync();
        var since = DateTime.UtcNow.AddMinutes(-10);
        var solving = await db.PuzzleAttempts.AsNoTracking().Where(a => a.CreatedAt >= since && userIds.Contains(a.UserId)).Select(a => a.UserId).Distinct().ToListAsync();
        var result = new Dictionary<int, string>();
        foreach (var id in solving)
        {
            result[id] = L.T($"Solving puzzles");
        }

        foreach (var g in playing)
        {
            foreach (var id in new[] { g.WhiteUserId, g.BlackUserId }.OfType<int>())
            {
                result[id] = L.T($"Playing a {g.Name} game");
            }
        }

        return result;
    }

    public static PublicUserDto WithActivity(PublicUserDto user, IReadOnlyDictionary<int, string> activity) => new()
    {
        Id = user.Id, Username = user.Username, FullName = user.FullName, Rating = user.Rating, ProfileImageId = user.ProfileImageId,
        CountryName = user.CountryName, IsOnline = user.IsOnline, CurrentActivity = activity.GetValueOrDefault(user.Id)
    };

    public static Task<bool> AreFriendsAsync(CoachessDbContext db, int a, int b) =>
        db.Friendships.AnyAsync(f => f.Status == FriendshipStatus.Accepted && ((f.RequesterId == a && f.AddresseeId == b) || (f.RequesterId == b && f.AddresseeId == a)));
}

public interface IFriendService
{
    Task<PagedResult<FriendDto>> GetAsync(FriendSearch search);
    Task<PagedResult<UserLookupDto>> FindUsersAsync(UserLookupSearch search);
    Task<FriendDto> SendRequestAsync(FriendRequestCreate request);
    Task<FriendDto> RespondAsync(int friendshipId, bool accept);
    Task RemoveAsync(int friendshipId);
}

public sealed class FriendService(CoachessDbContext db, ICurrentUserService currentUser, IMessagePublisher publisher) : IFriendService
{
    public async Task<PagedResult<FriendDto>> GetAsync(FriendSearch search)
    {
        var userId = currentUser.UserId;
        var onlineSince = DateTime.UtcNow - Projections.OnlineWindow;
        var query = db.Friendships.AsNoTracking().Where(f => f.RequesterId == userId || f.AddresseeId == userId);
        query = search.Status.HasValue ? query.Where(f => f.Status == search.Status) : query.Where(f => f.Status != FriendshipStatus.Declined);
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(f => (f.RequesterId == userId ? f.Addressee.Username : f.Requester.Username).Contains(search.Search));
        }

        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(f => f.Status == FriendshipStatus.Pending).ThenByDescending(f => f.CreatedAt).Skip(search.Skip).Take(search.PageSize)
            .Select(f => new
            {
                f.Id, f.Status, f.CreatedAt, IsIncoming = f.AddresseeId == userId,
                Other = f.RequesterId == userId
                    ? new PublicUserDto { Id = f.Addressee.Id, Username = f.Addressee.Username, FullName = f.Addressee.FirstName + " " + f.Addressee.LastName, Rating = f.Addressee.Rating, ProfileImageId = f.Addressee.ProfileImageId, CountryName = f.Addressee.Country != null ? f.Addressee.Country.Name : null, IsOnline = f.Addressee.LastSeenAt >= onlineSince }
                    : new PublicUserDto { Id = f.Requester.Id, Username = f.Requester.Username, FullName = f.Requester.FirstName + " " + f.Requester.LastName, Rating = f.Requester.Rating, ProfileImageId = f.Requester.ProfileImageId, CountryName = f.Requester.Country != null ? f.Requester.Country.Name : null, IsOnline = f.Requester.LastSeenAt >= onlineSince }
            }).ToListAsync();
        var activity = await Activity.CurrentAsync(db, rows.Select(r => r.Other.Id).ToList());
        var items = rows.Select(r => new FriendDto { FriendshipId = r.Id, Status = r.Status, CreatedAt = r.CreatedAt, IsIncoming = r.IsIncoming, User = Activity.WithActivity(r.Other, activity) }).ToList();
        return new PagedResult<FriendDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<PagedResult<UserLookupDto>> FindUsersAsync(UserLookupSearch search)
    {
        var userId = currentUser.UserId;
        var query = db.Users.AsNoTracking().Where(u => u.Id != userId && u.IsActive);
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            var term = search.Search.Trim();
            query = query.Where(u => u.Username.Contains(term) || (u.FirstName + " " + u.LastName).Contains(term));
        }

        var total = await query.CountAsync();
        var users = await query.OrderBy(u => u.Username).Skip(search.Skip).Take(search.PageSize)
            .Select(Projections.PublicUser(DateTime.UtcNow - Projections.OnlineWindow)).ToListAsync();
        var ids = users.Select(u => u.Id).ToList();
        var relations = await db.Friendships.AsNoTracking()
            .Where(f => (f.RequesterId == userId && ids.Contains(f.AddresseeId)) || (f.AddresseeId == userId && ids.Contains(f.RequesterId)))
            .Select(f => new { Other = f.RequesterId == userId ? f.AddresseeId : f.RequesterId, f.Status }).ToListAsync();
        var items = users.Select(u =>
        {
            var relation = relations.FirstOrDefault(r => r.Other == u.Id);
            return new UserLookupDto { User = u, FriendshipStatus = relation?.Status, CanSendRequest = relation is null || relation.Status == FriendshipStatus.Declined };
        }).ToList();
        return new PagedResult<UserLookupDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<FriendDto> SendRequestAsync(FriendRequestCreate request)
    {
        var userId = currentUser.UserId;
        if (request.UserId == userId)
        {
            throw new BusinessException(L.T($"You cannot send a request to yourself."));
        }

        var target = await db.Users.AsNoTracking().Where(u => u.Id == request.UserId && u.IsActive).Select(u => new { u.Id }).FirstOrDefaultAsync()
                     ?? throw new NotFoundException(L.T($"User not found."));
        var existing = await db.Friendships.FirstOrDefaultAsync(f => (f.RequesterId == userId && f.AddresseeId == target.Id) || (f.RequesterId == target.Id && f.AddresseeId == userId));
        if (existing is { Status: FriendshipStatus.Accepted })
        {
            throw new ConflictException(L.T($"You are already friends."));
        }

        if (existing is { Status: FriendshipStatus.Pending })
        {
            throw new ConflictException(existing.AddresseeId == userId ? L.T($"This user has already sent you a request – accept it in your request list.") : L.T($"The request has already been sent."));
        }

        if (existing is not null)
        {
            db.Friendships.Remove(existing);
        }

        var friendship = new Friendship { RequesterId = userId, AddresseeId = target.Id, Status = FriendshipStatus.Pending, CreatedAt = DateTime.UtcNow };
        db.Friendships.Add(friendship);
        await db.SaveChangesAsync();
        var me = await db.Users.Where(u => u.Id == userId).Select(u => u.Username).SingleAsync();
        await publisher.NotifyAsync(target.Id, $"New friend request", $"{me} sent you a friend request.", NotificationType.Social);
        return await LoadAsync(friendship.Id);
    }

    public async Task<FriendDto> RespondAsync(int friendshipId, bool accept)
    {
        var friendship = await db.Friendships.Include(f => f.Addressee).FirstOrDefaultAsync(f => f.Id == friendshipId && f.AddresseeId == currentUser.UserId)
                         ?? throw new NotFoundException(L.T($"Request not found."));
        if (friendship.Status != FriendshipStatus.Pending)
        {
            throw new BusinessException(L.T($"This request has already been answered."));
        }

        friendship.Status = accept ? FriendshipStatus.Accepted : FriendshipStatus.Declined;
        friendship.RespondedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        if (accept)
        {
            await publisher.NotifyAsync(friendship.RequesterId, $"Request accepted", $"{friendship.Addressee.Username} accepted your friend request.", NotificationType.Social);
        }

        return await LoadAsync(friendship.Id);
    }

    public async Task RemoveAsync(int friendshipId)
    {
        var userId = currentUser.UserId;
        var friendship = await db.Friendships.FirstOrDefaultAsync(f => f.Id == friendshipId && (f.RequesterId == userId || f.AddresseeId == userId))
                         ?? throw new NotFoundException(L.T($"Friendship not found."));
        db.Friendships.Remove(friendship);
        await db.SaveChangesAsync();
    }

    private async Task<FriendDto> LoadAsync(int id)
    {
        var page = await GetAsync(new FriendSearch { PageSize = Paging.MaxPageSize, Status = null });
        return page.Items.FirstOrDefault(f => f.FriendshipId == id)
               ?? await db.Friendships.AsNoTracking().Where(f => f.Id == id).Select(f => new FriendDto
               {
                   FriendshipId = f.Id, Status = f.Status, CreatedAt = f.CreatedAt, IsIncoming = f.AddresseeId == currentUser.UserId,
                   User = new PublicUserDto { Id = f.Addressee.Id, Username = f.Addressee.Username, FullName = f.Addressee.FirstName + " " + f.Addressee.LastName, Rating = f.Addressee.Rating }
               }).SingleAsync();
    }
}

public interface IChallengeService
{
    Task<PagedResult<ChallengeDto>> GetMineAsync(BaseSearch search);
    Task<ChallengeDto> CreateAsync(CreateChallengeRequest request);
    Task<ChallengeDto> AcceptAsync(int id);
    Task<ChallengeDto> DeclineAsync(int id);
    Task<ChallengeDto> CancelAsync(int id);
}

public sealed class ChallengeService(CoachessDbContext db, ICurrentUserService currentUser, IMessagePublisher publisher, IGameRealtimeNotifier realtime) : IChallengeService
{
    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(30);

    public async Task<PagedResult<ChallengeDto>> GetMineAsync(BaseSearch search)
    {
        var userId = currentUser.UserId;
        var since = DateTime.UtcNow - ChallengeLifetime;
        var query = db.Challenges.AsNoTracking().Where(c => (c.ChallengerId == userId || c.ChallengedId == userId) && (c.Status != ChallengeStatus.Pending || c.CreatedAt >= since));
        var total = await query.CountAsync();
        var onlineSince = DateTime.UtcNow - Projections.OnlineWindow;
        var items = await query.OrderByDescending(c => c.CreatedAt).Skip(search.Skip).Take(search.PageSize).Select(c => new ChallengeDto
        {
            Id = c.Id,
            Challenger = new PublicUserDto { Id = c.Challenger.Id, Username = c.Challenger.Username, FullName = c.Challenger.FirstName + " " + c.Challenger.LastName, Rating = c.Challenger.Rating, ProfileImageId = c.Challenger.ProfileImageId, IsOnline = c.Challenger.LastSeenAt >= onlineSince },
            Challenged = new PublicUserDto { Id = c.Challenged.Id, Username = c.Challenged.Username, FullName = c.Challenged.FirstName + " " + c.Challenged.LastName, Rating = c.Challenged.Rating, ProfileImageId = c.Challenged.ProfileImageId, IsOnline = c.Challenged.LastSeenAt >= onlineSince },
            TimeControlName = c.TimeControl.Name,
            Status = c.Status,
            IsIncoming = c.ChallengedId == userId,
            GameId = c.GameId,
            CreatedAt = c.CreatedAt
        }).ToListAsync();
        return new PagedResult<ChallengeDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<ChallengeDto> CreateAsync(CreateChallengeRequest request)
    {
        var userId = currentUser.UserId;
        if (!await Activity.AreFriendsAsync(db, userId, request.ChallengedUserId))
        {
            throw new ForbiddenException(L.T($"You can challenge only friends."));
        }

        if (!await db.TimeControls.AnyAsync(t => t.Id == request.TimeControlId))
        {
            throw new ValidationAppException(nameof(request.TimeControlId), L.T($"The selected time control does not exist."));
        }

        var since = DateTime.UtcNow - ChallengeLifetime;
        if (await db.Challenges.AnyAsync(c => c.ChallengerId == userId && c.ChallengedId == request.ChallengedUserId && c.Status == ChallengeStatus.Pending && c.CreatedAt >= since))
        {
            throw new ConflictException(L.T($"You have already challenged this friend. Wait for an answer."));
        }

        var challenge = new Challenge { ChallengerId = userId, ChallengedId = request.ChallengedUserId, TimeControlId = request.TimeControlId, Status = ChallengeStatus.Pending, CreatedAt = DateTime.UtcNow };
        db.Challenges.Add(challenge);
        await db.SaveChangesAsync();
        var me = await db.Users.Where(u => u.Id == userId).Select(u => u.Username).SingleAsync();
        await publisher.NotifyAsync(request.ChallengedUserId, $"New challenge", $"{me} challenged you to a game.", NotificationType.Game);
        return await LoadAsync(challenge.Id);
    }

    public async Task<ChallengeDto> AcceptAsync(int id)
    {
        var userId = currentUser.UserId;
        var challenge = await db.Challenges.Include(c => c.TimeControl).Include(c => c.Challenger).Include(c => c.Challenged)
                            .FirstOrDefaultAsync(c => c.Id == id && c.ChallengedId == userId)
                        ?? throw new NotFoundException(L.T($"Challenge not found."));
        EnsurePending(challenge);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var game = GameFactory.Create(challenge.ChallengerId, challenge.ChallengedId, challenge.TimeControl, challenge.Challenger.Rating, challenge.Challenged.Rating);
        db.Games.Add(game);
        await db.SaveChangesAsync();
        challenge.Status = ChallengeStatus.Accepted;
        challenge.RespondedAt = DateTime.UtcNow;
        challenge.GameId = game.Id;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await realtime.MatchFoundAsync(challenge.ChallengerId, game.Id);
        await publisher.NotifyAsync(challenge.ChallengerId, $"Challenge accepted", $"{challenge.Challenged.Username} accepted the challenge. The game is starting!", NotificationType.Game);
        return await LoadAsync(id);
    }

    public async Task<ChallengeDto> DeclineAsync(int id)
    {
        var challenge = await db.Challenges.Include(c => c.Challenged).FirstOrDefaultAsync(c => c.Id == id && c.ChallengedId == currentUser.UserId)
                        ?? throw new NotFoundException(L.T($"Challenge not found."));
        EnsurePending(challenge);
        challenge.Status = ChallengeStatus.Declined;
        challenge.RespondedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await publisher.NotifyAsync(challenge.ChallengerId, $"Challenge declined", $"{challenge.Challenged.Username} declined the challenge.", NotificationType.Game);
        return await LoadAsync(id);
    }

    public async Task<ChallengeDto> CancelAsync(int id)
    {
        var challenge = await db.Challenges.FirstOrDefaultAsync(c => c.Id == id && c.ChallengerId == currentUser.UserId)
                        ?? throw new NotFoundException(L.T($"Challenge not found."));
        EnsurePending(challenge);
        challenge.Status = ChallengeStatus.Cancelled;
        challenge.RespondedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await LoadAsync(id);
    }

    private static void EnsurePending(Challenge challenge)
    {
        if (challenge.Status != ChallengeStatus.Pending || challenge.CreatedAt < DateTime.UtcNow - ChallengeLifetime)
        {
            throw new BusinessException(L.T($"The challenge is no longer active."));
        }
    }

    private async Task<ChallengeDto> LoadAsync(int id)
    {
        var page = await GetMineAsync(new BaseSearch { PageSize = Paging.MaxPageSize });
        return page.Items.FirstOrDefault(c => c.Id == id) ?? throw new NotFoundException(L.T($"Challenge not found."));
    }
}

public interface IMessageService
{
    Task<PagedResult<MessageDto>> GetConversationAsync(int friendUserId, BaseSearch search);
    Task<MessageDto> SendAsync(int friendUserId, SendMessageRequest request);
}

public sealed class MessageService(CoachessDbContext db, ICurrentUserService currentUser, IMessagePublisher publisher) : IMessageService
{
    public async Task<PagedResult<MessageDto>> GetConversationAsync(int friendUserId, BaseSearch search)
    {
        var userId = currentUser.UserId;
        await EnsureFriendsAsync(userId, friendUserId);
        var query = db.DirectMessages.AsNoTracking().Where(m => (m.SenderId == userId && m.ReceiverId == friendUserId) || (m.SenderId == friendUserId && m.ReceiverId == userId));
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(m => m.SentAt).Skip(search.Skip).Take(search.PageSize)
            .Select(m => new MessageDto { Id = m.Id, SenderId = m.SenderId, Content = m.Content, SentAt = m.SentAt, ReadAt = m.ReadAt, IsMine = m.SenderId == userId })
            .ToListAsync();
        await db.DirectMessages.Where(m => m.SenderId == friendUserId && m.ReceiverId == userId && m.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ReadAt, DateTime.UtcNow));
        return new PagedResult<MessageDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<MessageDto> SendAsync(int friendUserId, SendMessageRequest request)
    {
        var userId = currentUser.UserId;
        await EnsureFriendsAsync(userId, friendUserId);
        var message = new DirectMessage { SenderId = userId, ReceiverId = friendUserId, Content = request.Content.Trim(), SentAt = DateTime.UtcNow };
        db.DirectMessages.Add(message);
        await db.SaveChangesAsync();
        var sender = await db.Users.Where(u => u.Id == userId).Select(u => u.Username).SingleAsync();
        await publisher.NotifyAsync(friendUserId, $"New message", $"{sender}: {Truncate(message.Content, 80)}", NotificationType.Social);
        return new MessageDto { Id = message.Id, SenderId = userId, Content = message.Content, SentAt = message.SentAt, IsMine = true };
    }

    private async Task EnsureFriendsAsync(int userId, int friendId)
    {
        if (!await Activity.AreFriendsAsync(db, userId, friendId))
        {
            throw new ForbiddenException(L.T($"You can exchange messages only with friends."));
        }
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max] + "…";
}
