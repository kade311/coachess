using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Model.Exceptions;
using Coachess.Model.Localization;
using Coachess.Services.Database.Entities;
using Coachess.Services.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Coachess.Services.Services;

public interface IReferenceService<T> where T : class, IReferenceEntity
{
    Task<PagedResult<ReferenceDto>> SearchAsync(ReferenceSearch search);
    Task<IReadOnlyList<LookupItem>> LookupAsync();
    Task<ReferenceDto> GetAsync(int id);
    Task<ReferenceDto> CreateAsync(ReferenceUpsertRequest request);
    Task<ReferenceDto> UpdateAsync(int id, ReferenceUpsertRequest request);
    Task DeleteAsync(int id);
}

public sealed class ReferenceService<T>(CoachessDbContext db, IMemoryCache cache) : IReferenceService<T> where T : class, IReferenceEntity, new()
{
    private static string CacheKey => "lookup:" + typeof(T).Name;

    public async Task<PagedResult<ReferenceDto>> SearchAsync(ReferenceSearch search)
    {
        var query = db.Set<T>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(x => x.Name.Contains(search.Search) || (x.Code != null && x.Code.Contains(search.Search)));
        }

        var total = await query.CountAsync();
        var page = await query.OrderBy(x => x.Name).Skip(search.Skip).Take(search.PageSize).ToListAsync();
        var usage = await UsageAsync(page.Select(p => p.Id).ToList());
        return new PagedResult<ReferenceDto>
        {
            Items = page.Select(x => Map(x, usage.GetValueOrDefault(x.Id))).ToList(),
            TotalCount = total,
            Page = search.Page,
            PageSize = search.PageSize
        };
    }

    public async Task<IReadOnlyList<LookupItem>> LookupAsync() =>
        await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);
            return (IReadOnlyList<LookupItem>)await db.Set<T>().AsNoTracking().OrderBy(x => x.Name)
                .Select(x => new LookupItem { Id = x.Id, Name = x.Code != null && typeof(T) == typeof(FideTitle) ? x.Code + " – " + x.Name : x.Name })
                .Take(Paging.MaxPageSize * 3).ToListAsync();
        }) ?? [];

    public async Task<ReferenceDto> GetAsync(int id)
    {
        var entity = await db.Set<T>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException(L.T($"Record not found."));
        var usage = await UsageAsync([id]);
        return Map(entity, usage.GetValueOrDefault(id));
    }

    public async Task<ReferenceDto> CreateAsync(ReferenceUpsertRequest request)
    {
        await EnsureUniqueAsync(request, null);
        var entity = new T { Name = request.Name.Trim(), Code = Normalize(request.Code), Description = Normalize(request.Description) };
        db.Set<T>().Add(entity);
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
        return Map(entity, 0);
    }

    public async Task<ReferenceDto> UpdateAsync(int id, ReferenceUpsertRequest request)
    {
        var entity = await db.Set<T>().FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException(L.T($"Record not found."));
        await EnsureUniqueAsync(request, id);
        entity.Name = request.Name.Trim();
        entity.Code = Normalize(request.Code);
        entity.Description = Normalize(request.Description);
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
        return await GetAsync(id);
    }

    public async Task DeleteAsync(int id)
    {
        var entity = await db.Set<T>().FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException(L.T($"Record not found."));
        var usage = (await UsageAsync([id])).GetValueOrDefault(id);
        if (usage > 0)
        {
            throw new ConflictException(L.T($"The record '{entity.Name}' cannot be deleted because {usage} other records use it."));
        }

        db.Set<T>().Remove(entity);
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
    }

    private async Task EnsureUniqueAsync(ReferenceUpsertRequest request, int? id)
    {
        var name = request.Name.Trim();
        if (await db.Set<T>().AnyAsync(x => x.Name == name && x.Id != id))
        {
            throw new ValidationAppException(nameof(request.Name), L.T($"A record with this name already exists."));
        }

        var code = Normalize(request.Code);
        if (code is not null && await db.Set<T>().AnyAsync(x => x.Code == code && x.Id != id))
        {
            throw new ValidationAppException(nameof(request.Code), L.T($"A record with this code already exists."));
        }
    }

    private async Task<Dictionary<int, int>> UsageAsync(IReadOnlyCollection<int> ids)
    {
        var groups = new List<(int Id, int Count)>();
        if (typeof(T) == typeof(Country))
        {
            groups.AddRange(await Count(db.Users.Where(u => u.CountryId != null && ids.Contains(u.CountryId.Value)).GroupBy(u => u.CountryId!.Value)));
            groups.AddRange(await Count(db.Clubs.Where(c => ids.Contains(c.CountryId)).GroupBy(c => c.CountryId)));
        }
        else if (typeof(T) == typeof(FideTitle))
        {
            groups.AddRange(await Count(db.CoachProfiles.Where(c => c.FideTitleId != null && ids.Contains(c.FideTitleId.Value)).GroupBy(c => c.FideTitleId!.Value)));
        }
        else if (typeof(T) == typeof(Specialization))
        {
            groups.AddRange(await Count(db.CoachProfiles.Where(c => ids.Contains(c.SpecializationId)).GroupBy(c => c.SpecializationId)));
        }
        else if (typeof(T) == typeof(PuzzleTheme))
        {
            groups.AddRange(await Count(db.Puzzles.Where(p => ids.Contains(p.PuzzleThemeId)).GroupBy(p => p.PuzzleThemeId)));
            groups.AddRange(await Count(db.VideoGuides.Where(v => v.PuzzleThemeId != null && ids.Contains(v.PuzzleThemeId.Value)).GroupBy(v => v.PuzzleThemeId!.Value)));
            groups.AddRange(await Count(db.Courses.Where(v => v.PuzzleThemeId != null && ids.Contains(v.PuzzleThemeId.Value)).GroupBy(v => v.PuzzleThemeId!.Value)));
        }
        else if (typeof(T) == typeof(ContentCategory))
        {
            groups.AddRange(await Count(db.VideoGuides.Where(v => ids.Contains(v.ContentCategoryId)).GroupBy(v => v.ContentCategoryId)));
            groups.AddRange(await Count(db.Courses.Where(v => ids.Contains(v.ContentCategoryId)).GroupBy(v => v.ContentCategoryId)));
        }
        else if (typeof(T) == typeof(TournamentFormat))
        {
            groups.AddRange(await Count(db.Tournaments.Where(t => ids.Contains(t.TournamentFormatId)).GroupBy(t => t.TournamentFormatId)));
        }
        else if (typeof(T) == typeof(DocumentType))
        {
            groups.AddRange(await Count(db.CoachDocuments.Where(d => ids.Contains(d.DocumentTypeId)).GroupBy(d => d.DocumentTypeId)));
        }

        return groups.GroupBy(g => g.Id).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));
    }

    private static async Task<List<(int Id, int Count)>> Count<TEntity>(IQueryable<IGrouping<int, TEntity>> grouped) =>
        (await grouped.Select(g => new { g.Key, Count = g.Count() }).ToListAsync()).Select(x => (x.Key, x.Count)).ToList();

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ReferenceDto Map(T x, int usage) => new() { Id = x.Id, Name = x.Name, Code = x.Code, Description = x.Description, UsageCount = usage };
}

public interface ITimeControlService
{
    Task<PagedResult<TimeControlDto>> SearchAsync(ReferenceSearch search);
    Task<IReadOnlyList<TimeControlDto>> AllAsync();
    Task<TimeControlDto> CreateAsync(TimeControlUpsertRequest request);
    Task<TimeControlDto> UpdateAsync(int id, TimeControlUpsertRequest request);
    Task DeleteAsync(int id);
}

public sealed class TimeControlService(CoachessDbContext db, IMemoryCache cache) : ITimeControlService
{
    private const string CacheKey = "lookup:timecontrols";

    public async Task<PagedResult<TimeControlDto>> SearchAsync(ReferenceSearch search)
    {
        var query = db.TimeControls.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(t => t.Name.Contains(search.Search));
        }

        var total = await query.CountAsync();
        var items = await query.OrderBy(t => t.Category).ThenBy(t => t.BaseMinutes).Skip(search.Skip).Take(search.PageSize)
            .Select(t => new TimeControlDto
            {
                Id = t.Id, Name = t.Name, Category = t.Category, BaseMinutes = t.BaseMinutes, IncrementSeconds = t.IncrementSeconds,
                UsageCount = db.Games.Count(g => g.TimeControlId == t.Id) + db.Tournaments.Count(x => x.TimeControlId == t.Id)
            }).ToListAsync();
        return new PagedResult<TimeControlDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<IReadOnlyList<TimeControlDto>> AllAsync() =>
        await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);
            return (IReadOnlyList<TimeControlDto>)await db.TimeControls.AsNoTracking().OrderBy(t => t.Category).ThenBy(t => t.BaseMinutes)
                .Take(Paging.MaxPageSize)
                .Select(t => new TimeControlDto { Id = t.Id, Name = t.Name, Category = t.Category, BaseMinutes = t.BaseMinutes, IncrementSeconds = t.IncrementSeconds })
                .ToListAsync();
        }) ?? [];

    public async Task<TimeControlDto> CreateAsync(TimeControlUpsertRequest request)
    {
        if (await db.TimeControls.AnyAsync(t => t.Name == request.Name.Trim()))
        {
            throw new ValidationAppException(nameof(request.Name), L.T($"A time control with this name already exists."));
        }

        var entity = new TimeControl { Name = request.Name.Trim(), Category = request.Category, BaseMinutes = request.BaseMinutes, IncrementSeconds = request.IncrementSeconds };
        db.TimeControls.Add(entity);
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
        return new TimeControlDto { Id = entity.Id, Name = entity.Name, Category = entity.Category, BaseMinutes = entity.BaseMinutes, IncrementSeconds = entity.IncrementSeconds };
    }

    public async Task<TimeControlDto> UpdateAsync(int id, TimeControlUpsertRequest request)
    {
        var entity = await db.TimeControls.FirstOrDefaultAsync(t => t.Id == id) ?? throw new NotFoundException(L.T($"Time control not found."));
        if (await db.TimeControls.AnyAsync(t => t.Name == request.Name.Trim() && t.Id != id))
        {
            throw new ValidationAppException(nameof(request.Name), L.T($"A time control with this name already exists."));
        }

        entity.Name = request.Name.Trim();
        entity.Category = request.Category;
        entity.BaseMinutes = request.BaseMinutes;
        entity.IncrementSeconds = request.IncrementSeconds;
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
        return new TimeControlDto { Id = entity.Id, Name = entity.Name, Category = entity.Category, BaseMinutes = entity.BaseMinutes, IncrementSeconds = entity.IncrementSeconds };
    }

    public async Task DeleteAsync(int id)
    {
        var entity = await db.TimeControls.FirstOrDefaultAsync(t => t.Id == id) ?? throw new NotFoundException(L.T($"Time control not found."));
        var used = await db.Games.AnyAsync(g => g.TimeControlId == id) || await db.Tournaments.AnyAsync(t => t.TimeControlId == id)
                   || await db.MatchmakingTickets.AnyAsync(t => t.TimeControlId == id) || await db.Challenges.AnyAsync(c => c.TimeControlId == id);
        if (used)
        {
            throw new ConflictException(L.T($"The time control '{entity.Name}' cannot be deleted because it is used in games or tournaments."));
        }

        db.TimeControls.Remove(entity);
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
    }
}

public interface ISubscriptionPlanService
{
    Task<PagedResult<SubscriptionPlanDto>> SearchAsync(ReferenceSearch search);
    Task<IReadOnlyList<SubscriptionPlanDto>> ActiveAsync();
    Task<SubscriptionPlanDto> CreateAsync(SubscriptionPlanUpsertRequest request);
    Task<SubscriptionPlanDto> UpdateAsync(int id, SubscriptionPlanUpsertRequest request);
    Task DeleteAsync(int id);
}

public sealed class SubscriptionPlanService(CoachessDbContext db, IMemoryCache cache) : ISubscriptionPlanService
{
    private const string CacheKey = "lookup:plans";

    public async Task<PagedResult<SubscriptionPlanDto>> SearchAsync(ReferenceSearch search)
    {
        var query = db.SubscriptionPlans.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(p => p.Name.Contains(search.Search));
        }

        var total = await query.CountAsync();
        var items = await query.OrderBy(p => p.Interval).Skip(search.Skip).Take(search.PageSize)
            .Select(p => new SubscriptionPlanDto
            {
                Id = p.Id, Name = p.Name, Interval = p.Interval, PriceCents = p.PriceCents, Description = p.Description, IsActive = p.IsActive,
                UsageCount = db.Subscriptions.Count(s => s.SubscriptionPlanId == p.Id)
            }).ToListAsync();
        return new PagedResult<SubscriptionPlanDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<IReadOnlyList<SubscriptionPlanDto>> ActiveAsync() =>
        await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);
            return (IReadOnlyList<SubscriptionPlanDto>)await db.SubscriptionPlans.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Interval)
                .Select(p => new SubscriptionPlanDto { Id = p.Id, Name = p.Name, Interval = p.Interval, PriceCents = p.PriceCents, Description = p.Description, IsActive = p.IsActive })
                .ToListAsync();
        }) ?? [];

    public async Task<SubscriptionPlanDto> CreateAsync(SubscriptionPlanUpsertRequest request)
    {
        if (await db.SubscriptionPlans.AnyAsync(p => p.Name == request.Name.Trim()))
        {
            throw new ValidationAppException(nameof(request.Name), L.T($"A plan with this name already exists."));
        }

        var entity = new SubscriptionPlan { Name = request.Name.Trim(), Interval = request.Interval, PriceCents = request.PriceCents, Description = request.Description, IsActive = request.IsActive };
        db.SubscriptionPlans.Add(entity);
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
        return Map(entity);
    }

    public async Task<SubscriptionPlanDto> UpdateAsync(int id, SubscriptionPlanUpsertRequest request)
    {
        var entity = await db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == id) ?? throw new NotFoundException(L.T($"Plan not found."));
        if (await db.SubscriptionPlans.AnyAsync(p => p.Name == request.Name.Trim() && p.Id != id))
        {
            throw new ValidationAppException(nameof(request.Name), L.T($"A plan with this name already exists."));
        }

        entity.Name = request.Name.Trim();
        entity.Interval = request.Interval;
        entity.PriceCents = request.PriceCents;
        entity.Description = request.Description;
        entity.IsActive = request.IsActive;
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
        return Map(entity);
    }

    public async Task DeleteAsync(int id)
    {
        var entity = await db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == id) ?? throw new NotFoundException(L.T($"Plan not found."));
        if (await db.Subscriptions.AnyAsync(s => s.SubscriptionPlanId == id))
        {
            throw new ConflictException(L.T($"The plan '{entity.Name}' has subscriptions and cannot be deleted. Deactivate it instead."));
        }

        db.SubscriptionPlans.Remove(entity);
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
    }

    private static SubscriptionPlanDto Map(SubscriptionPlan p) =>
        new() { Id = p.Id, Name = p.Name, Interval = p.Interval, PriceCents = p.PriceCents, Description = p.Description, IsActive = p.IsActive };
}
