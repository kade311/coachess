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
using Microsoft.Extensions.Caching.Memory;

namespace Coachess.Services.Services;

public static class EloMath
{
    public const int PuzzleK = 24;
    public const int GameK = 32;

    public static double Expected(double rating, double opponentRating) => 1.0 / (1.0 + Math.Pow(10, (opponentRating - rating) / 400.0));

    public static int Change(int rating, int opponentRating, double score, int k) => (int)Math.Round(k * (score - Expected(rating, opponentRating)));
}

public interface IPuzzleService
{
    Task<PagedResult<PuzzleListItemDto>> SearchAsync(PuzzleSearch search);
    Task<PuzzleDto> GetAsync(int id);
    Task<PuzzleDto> GetDailyAsync();
    Task<IReadOnlyList<PuzzleDto>> GetBatchAsync(PuzzleBatchRequest request);
    Task<PuzzleDto> CreateAsync(PuzzleUpsertRequest request);
    Task<PuzzleDto> UpdateAsync(int id, PuzzleUpsertRequest request);
    Task DeleteAsync(int id);
    Task<PuzzleAttemptResultDto> SubmitAttemptAsync(int puzzleId, PuzzleAttemptRequest request);
    Task<PuzzleStatsDto> GetMyStatsAsync();
}

public sealed class PuzzleService(CoachessDbContext db, ICurrentUserService currentUser, CoachessSettings settings, IMemoryCache cache) : IPuzzleService
{
    public async Task<PagedResult<PuzzleListItemDto>> SearchAsync(PuzzleSearch search)
    {
        var query = VisibleQuery();
        if (search.PuzzleThemeId.HasValue)
        {
            query = query.Where(p => p.PuzzleThemeId == search.PuzzleThemeId);
        }

        if (search.Phase.HasValue)
        {
            query = query.Where(p => p.Phase == search.Phase);
        }

        if (search.MinRating.HasValue)
        {
            query = query.Where(p => p.Rating >= search.MinRating);
        }

        if (search.MaxRating.HasValue)
        {
            query = query.Where(p => p.Rating <= search.MaxRating);
        }

        if (search.IsActive.HasValue && currentUser.IsAdmin)
        {
            query = query.Where(p => p.IsActive == search.IsActive);
        }

        if (search.ClubId.HasValue)
        {
            query = query.Where(p => p.ClubId == search.ClubId);
        }

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(p => p.Title.Contains(search.Search) || p.PuzzleTheme.Name.Contains(search.Search));
        }

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(p => p.CreatedAt).Skip(search.Skip).Take(search.PageSize).Select(ListItem).ToListAsync();
        return new PagedResult<PuzzleListItemDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<PuzzleDto> GetAsync(int id)
    {
        var puzzle = await VisibleQuery().Where(p => p.Id == id).Select(Details).FirstOrDefaultAsync() ?? throw new NotFoundException(L.T($"Puzzle not found."));
        return Finish(puzzle);
    }

    public async Task<PuzzleDto> GetDailyAsync()
    {
        var day = DateTime.UtcNow.Date;
        var id = await cache.GetOrCreateAsync("daily-puzzle:" + day.ToString("yyyyMMdd"), async entry =>
        {
            entry.AbsoluteExpiration = day.AddDays(1);
            var ids = await db.Puzzles.AsNoTracking().Where(p => p.IsActive && p.ClubId == null).OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();
            if (ids.Count == 0)
            {
                throw new NotFoundException(L.T($"There are no puzzles available right now."));
            }

            return ids[(int)(day.Ticks / TimeSpan.TicksPerDay % ids.Count)];
        });
        return await GetAsync(id);
    }

    public async Task<IReadOnlyList<PuzzleDto>> GetBatchAsync(PuzzleBatchRequest request)
    {
        var userId = currentUser.UserId;
        var rating = await db.Users.Where(u => u.Id == userId).Select(u => u.PuzzleRating).SingleAsync();
        var query = VisibleQuery().Where(p => p.IsActive && p.ClubId == null);
        if (request.PuzzleThemeId.HasValue)
        {
            query = query.Where(p => p.PuzzleThemeId == request.PuzzleThemeId);
        }

        var min = request.MinRating ?? (request.Mode is PuzzleMode.Rush or PuzzleMode.Survival ? rating - 500 : 0);
        var max = request.MaxRating ?? (request.Mode is PuzzleMode.Rush or PuzzleMode.Survival ? rating + 500 : 4000);
        if (min > max)
        {
            throw new ValidationAppException(nameof(request.MinRating), L.T($"The minimum rating must be lower than the maximum."));
        }

        query = query.Where(p => p.Rating >= min && p.Rating <= max);
        var count = Math.Clamp(request.Count, 1, 50);
        var picked = await query.OrderBy(_ => Guid.NewGuid()).Take(count).Select(Details).ToListAsync();
        var ordered = request.Mode is PuzzleMode.Rush or PuzzleMode.Survival ? picked.OrderBy(p => p.Rating) : picked.AsEnumerable();
        return ordered.Select(Finish).ToList();
    }

    public async Task<PuzzleDto> CreateAsync(PuzzleUpsertRequest request)
    {
        var entity = new Puzzle { CreatedAt = DateTime.UtcNow, CreatedByUserId = currentUser.UserId };
        await ApplyAsync(entity, request);
        db.Puzzles.Add(entity);
        await db.SaveChangesAsync();
        return await GetAsync(entity.Id);
    }

    public async Task<PuzzleDto> UpdateAsync(int id, PuzzleUpsertRequest request)
    {
        var entity = await db.Puzzles.FirstOrDefaultAsync(p => p.Id == id) ?? throw new NotFoundException(L.T($"Puzzle not found."));
        await EnsureCanManageAsync(entity.ClubId);
        await ApplyAsync(entity, request);
        await db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task DeleteAsync(int id)
    {
        var entity = await db.Puzzles.FirstOrDefaultAsync(p => p.Id == id) ?? throw new NotFoundException(L.T($"Puzzle not found."));
        await EnsureCanManageAsync(entity.ClubId);
        if (await db.PuzzleAttempts.AnyAsync(a => a.PuzzleId == id) || await db.RecommendationLogs.AnyAsync(r => r.PuzzleId == id))
        {
            throw new ConflictException(L.T($"The puzzle has recorded attempts that are used to train the recommendation model, so it cannot be deleted. Deactivate it instead."));
        }

        db.Puzzles.Remove(entity);
        await db.SaveChangesAsync();
    }

    public async Task<PuzzleAttemptResultDto> SubmitAttemptAsync(int puzzleId, PuzzleAttemptRequest request)
    {
        var userId = currentUser.UserId;
        var puzzle = await VisibleQuery().Where(p => p.Id == puzzleId && p.IsActive).Select(p => new { p.Id, p.Rating }).FirstOrDefaultAsync()
                     ?? throw new NotFoundException(L.T($"Puzzle not found."));
        var isPremium = await Premium.IsPremiumAsync(db, userId);
        var today = DateTime.UtcNow.Date;
        var attemptsToday = await db.PuzzleAttempts.CountAsync(a => a.UserId == userId && a.CreatedAt >= today);
        if (!isPremium && request.Mode != PuzzleMode.Daily && attemptsToday >= settings.FreeDailyPuzzleLimit)
        {
            throw new ForbiddenException(L.T($"You have reached the daily limit of {settings.FreeDailyPuzzleLimit} puzzles. Coachess Premium gives you unlimited puzzles."));
        }

        if (request.RecommendationLogId.HasValue &&
            !await db.RecommendationLogs.AnyAsync(r => r.Id == request.RecommendationLogId && r.UserId == userId && r.PuzzleId == puzzleId))
        {
            throw new ValidationAppException(nameof(request.RecommendationLogId), L.T($"The recommendation does not belong to this puzzle."));
        }

        var user = await db.Users.FirstAsync(u => u.Id == userId);
        var before = user.PuzzleRating;
        var change = EloMath.Change(before, puzzle.Rating, request.Solved ? 1 : 0, EloMath.PuzzleK);
        user.PuzzleRating = Math.Max(100, before + change);
        db.PuzzleAttempts.Add(new PuzzleAttempt
        {
            UserId = userId,
            PuzzleId = puzzleId,
            Solved = request.Solved,
            TimeSpentSeconds = request.TimeSpentSeconds,
            MistakesCount = request.MistakesCount,
            Mode = request.Mode,
            UserRatingBefore = before,
            UserRatingAfter = user.PuzzleRating,
            UserGameRating = user.Rating,
            RecommendationLogId = request.RecommendationLogId,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        Recommender.RecommendationCache.Invalidate(cache, userId);
        var (streak, _) = await StreakAsync(userId);
        return new PuzzleAttemptResultDto
        {
            Solved = request.Solved,
            RatingBefore = before,
            RatingAfter = user.PuzzleRating,
            RatingChange = user.PuzzleRating - before,
            CurrentStreakDays = streak,
            RemainingFreeAttemptsToday = isPremium ? int.MaxValue : Math.Max(0, settings.FreeDailyPuzzleLimit - attemptsToday - 1)
        };
    }

    public async Task<PuzzleStatsDto> GetMyStatsAsync()
    {
        var userId = currentUser.UserId;
        var today = DateTime.UtcNow.Date;
        var isPremium = await Premium.IsPremiumAsync(db, userId);
        var rating = await db.Users.Where(u => u.Id == userId).Select(u => u.PuzzleRating).SingleAsync();
        var totals = await db.PuzzleAttempts.Where(a => a.UserId == userId).GroupBy(_ => 1)
            .Select(g => new { Total = g.Count(), Solved = g.Count(a => a.Solved), Today = g.Count(a => a.CreatedAt >= today), SolvedToday = g.Count(a => a.Solved && a.CreatedAt >= today) })
            .FirstOrDefaultAsync();
        var themes = await db.PuzzleAttempts.Where(a => a.UserId == userId).GroupBy(a => a.Puzzle.PuzzleTheme.Name)
            .Select(g => new ThemeAccuracyDto { ThemeName = g.Key, Attempts = g.Count(), Accuracy = g.Count(a => a.Solved) * 100.0 / g.Count() })
            .OrderByDescending(t => t.Attempts).Take(20).ToListAsync();
        var (streak, best) = await StreakAsync(userId);
        return new PuzzleStatsDto
        {
            PuzzleRating = rating,
            CurrentStreakDays = streak,
            BestStreakDays = best,
            SolvedToday = totals?.SolvedToday ?? 0,
            RemainingFreeAttemptsToday = isPremium ? int.MaxValue : Math.Max(0, settings.FreeDailyPuzzleLimit - (totals?.Today ?? 0)),
            IsPremium = isPremium,
            TotalSolved = totals?.Solved ?? 0,
            OverallAccuracy = totals is { Total: > 0 } ? Math.Round(totals.Solved * 100.0 / totals.Total, 1) : 0,
            Themes = themes
        };
    }

    private async Task<(int Current, int Best)> StreakAsync(int userId)
    {
        var since = DateTime.UtcNow.Date.AddDays(-365);
        var days = await db.PuzzleAttempts.Where(a => a.UserId == userId && a.Solved && a.CreatedAt >= since)
            .Select(a => a.CreatedAt.Date).Distinct().OrderByDescending(d => d).ToListAsync();
        if (days.Count == 0)
        {
            return (0, 0);
        }

        var best = 1;
        var run = 1;
        for (var i = 1; i < days.Count; i++)
        {
            run = days[i - 1].AddDays(-1) == days[i] ? run + 1 : 1;
            best = Math.Max(best, run);
        }

        var today = DateTime.UtcNow.Date;
        var current = 0;
        if (days[0] == today || days[0] == today.AddDays(-1))
        {
            current = 1;
            for (var i = 1; i < days.Count && days[i - 1].AddDays(-1) == days[i]; i++)
            {
                current++;
            }
        }

        return (current, best);
    }

    private IQueryable<Puzzle> VisibleQuery()
    {
        var query = db.Puzzles.AsNoTracking();
        if (currentUser.IsAdmin)
        {
            return query;
        }

        var userId = currentUser.UserId;
        return query.Where(p => p.IsActive && (p.ClubId == null || p.Club!.Memberships.Any(m => m.UserId == userId)));
    }

    private async Task EnsureCanManageAsync(int? clubId)
    {
        if (currentUser.IsAdmin)
        {
            return;
        }

        if (clubId is null || !await db.ClubMemberships.AnyAsync(m => m.ClubId == clubId && m.UserId == currentUser.UserId && m.Role == ClubRole.Admin))
        {
            throw new ForbiddenException(L.T($"Only a platform administrator or a club administrator can manage this puzzle."));
        }
    }

    private async Task ApplyAsync(Puzzle entity, PuzzleUpsertRequest request)
    {
        await EnsureCanManageAsync(request.ClubId);
        if (!await db.PuzzleThemes.AnyAsync(t => t.Id == request.PuzzleThemeId))
        {
            throw new ValidationAppException(nameof(request.PuzzleThemeId), L.T($"The selected theme does not exist."));
        }

        var moves = request.SolutionMoves.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (moves.Length % 2 == 0)
        {
            throw new ValidationAppException(nameof(request.SolutionMoves), L.T($"The solution must have an odd number of moves (player move, reply, player move...)."));
        }

        entity.Title = request.Title.Trim();
        entity.Fen = request.Fen.Trim();
        entity.SolutionMoves = string.Join(' ', moves);
        entity.Rating = request.Rating;
        entity.PuzzleThemeId = request.PuzzleThemeId;
        entity.Phase = request.Phase;
        entity.TargetWeakness = request.TargetWeakness;
        entity.Goal = request.Goal.Trim();
        entity.ClubId = request.ClubId;
        entity.IsActive = request.IsActive;
    }

    internal static PuzzleDto Finish(PuzzleRow p) => new()
    {
        Id = p.Id, Title = p.Title, Fen = p.Fen, Rating = p.Rating, PuzzleThemeId = p.PuzzleThemeId, ThemeName = p.ThemeName, Phase = p.Phase,
        TargetWeakness = p.TargetWeakness, IsActive = p.IsActive, AttemptCount = p.AttemptCount, SuccessRate = p.SuccessRate, ClubName = p.ClubName,
        Goal = p.Goal, SolutionMoves = p.SolutionMoves.Split(' ', StringSplitOptions.RemoveEmptyEntries), ClubId = p.ClubId, CreatedAt = p.CreatedAt
    };

    internal sealed class PuzzleRow
    {
        public int Id { get; init; }
        public string Title { get; init; } = null!;
        public string Fen { get; init; } = null!;
        public int Rating { get; init; }
        public int PuzzleThemeId { get; init; }
        public string ThemeName { get; init; } = null!;
        public GamePhase Phase { get; init; }
        public WeaknessTarget TargetWeakness { get; init; }
        public bool IsActive { get; init; }
        public int AttemptCount { get; init; }
        public double SuccessRate { get; init; }
        public string? ClubName { get; init; }
        public string Goal { get; init; } = null!;
        public string SolutionMoves { get; init; } = null!;
        public int? ClubId { get; init; }
        public DateTime CreatedAt { get; init; }
    }

    internal static readonly Expression<Func<Puzzle, PuzzleRow>> Details = p => new PuzzleRow
    {
        Id = p.Id,
        Title = p.Title,
        Fen = p.Fen,
        Rating = p.Rating,
        PuzzleThemeId = p.PuzzleThemeId,
        ThemeName = p.PuzzleTheme.Name,
        Phase = p.Phase,
        TargetWeakness = p.TargetWeakness,
        IsActive = p.IsActive,
        AttemptCount = p.Attempts.Count,
        SuccessRate = p.Attempts.Count == 0 ? 0 : p.Attempts.Count(a => a.Solved) * 100.0 / p.Attempts.Count,
        ClubName = p.Club != null ? p.Club.Name : null,
        Goal = p.Goal,
        SolutionMoves = p.SolutionMoves,
        ClubId = p.ClubId,
        CreatedAt = p.CreatedAt
    };

    private static readonly Expression<Func<Puzzle, PuzzleListItemDto>> ListItem = p => new PuzzleListItemDto
    {
        Id = p.Id,
        Title = p.Title,
        Fen = p.Fen,
        Rating = p.Rating,
        PuzzleThemeId = p.PuzzleThemeId,
        ThemeName = p.PuzzleTheme.Name,
        Phase = p.Phase,
        TargetWeakness = p.TargetWeakness,
        IsActive = p.IsActive,
        AttemptCount = p.Attempts.Count,
        SuccessRate = p.Attempts.Count == 0 ? 0 : p.Attempts.Count(a => a.Solved) * 100.0 / p.Attempts.Count,
        ClubName = p.Club != null ? p.Club.Name : null
    };
}
