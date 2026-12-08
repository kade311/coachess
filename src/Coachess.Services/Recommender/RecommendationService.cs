using System.Globalization;
using System.Text.Json;
using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Model.Enums;
using Coachess.Model.Exceptions;
using Coachess.Model.Localization;
using Coachess.Model.Messaging;
using Coachess.Services.Database.Entities;
using Coachess.Services.Database;
using Coachess.Services.Infrastructure;
using Coachess.Services.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Coachess.Services.Recommender;

public static class RecommendationCache
{
    /// <summary>Cache key per user and language (explanations are written in the request language).</summary>
    public static string ForUser(int userId, string? language = null) => $"recommendations:{userId}:{language ?? L.Current}";

    public static void Invalidate(Microsoft.Extensions.Caching.Memory.IMemoryCache cache, int userId)
    {
        cache.Remove(ForUser(userId, L.English));
        cache.Remove(ForUser(userId, L.BosnianCode));
    }
}

public interface IRecommendationService
{
    Task<IReadOnlyList<RecommendedPuzzleDto>> GetPuzzleRecommendationsAsync(int count);
    Task<WeaknessProfileDto> GetWeaknessProfileAsync();
    Task<IReadOnlyList<RecommendedContentDto>> GetContentRecommendationsAsync(int count);
}

public sealed class RecommendationService(
    CoachessDbContext db,
    ICurrentUserService currentUser,
    RecommenderModelStore modelStore,
    IMemoryCache cache) : IRecommendationService
{
    private const double TargetSuccess = 0.65;
    private const int CandidateLimit = 300;
    private const int RatingWindow = 600;
    private static CultureInfo Culture => L.Culture(L.Current);

    public async Task<IReadOnlyList<RecommendedPuzzleDto>> GetPuzzleRecommendationsAsync(int count)
    {
        count = Math.Clamp(count, 1, 10);
        var userId = currentUser.UserId;
        var cacheKey = RecommendationCache.ForUser(userId);
        if (cache.TryGetValue(cacheKey, out IReadOnlyList<RecommendedPuzzleDto>? cached) && cached is not null && cached.Count >= count)
        {
            return cached.Take(count).ToList();
        }

        var now = DateTime.UtcNow;
        var puzzles = await LearningDataLoader.LoadPuzzlesAsync(db);
        var state = await LearningDataLoader.LoadUserStateAsync(db, userId, puzzles);
        var stats = await LearningDataLoader.LoadPuzzleStatsAsync(db);
        var model = await modelStore.GetActiveAsync(db);

        var candidateIds = await db.Puzzles.AsNoTracking()
            .Where(p => p.IsActive && (p.ClubId == null || p.Club!.Memberships.Any(m => m.UserId == userId))
                        && p.Rating >= state.PuzzleRating - RatingWindow && p.Rating <= state.PuzzleRating + RatingWindow)
            .OrderBy(p => Math.Abs(p.Rating - state.PuzzleRating))
            .Select(p => p.Id).Take(CandidateLimit).ToListAsync();
        candidateIds = candidateIds.Where(id => !state.SolvedPuzzles.Contains(id)).ToList();
        if (candidateIds.Count == 0)
        {
            candidateIds = await db.Puzzles.AsNoTracking().Where(p => p.IsActive && p.ClubId == null).OrderBy(p => Math.Abs(p.Rating - state.PuzzleRating))
                .Select(p => p.Id).Take(count * 3).ToListAsync();
        }

        if (candidateIds.Count == 0)
        {
            throw new NotFoundException(L.T($"There are no puzzles available for a recommendation right now."));
        }

        var since = now.AddHours(-12);
        var recentlyShown = (await db.RecommendationLogs.AsNoTracking()
                .Where(r => r.UserId == userId && r.CreatedAt >= since && !db.PuzzleAttempts.Any(a => a.RecommendationLogId == r.Id))
                .Select(r => r.PuzzleId).ToListAsync())
            .ToHashSet();

        var candidates = candidateIds.Select(id => puzzles[id]).ToList();
        var rows = candidates.Select(p => state.BuildFeatures(p, stats.GetValueOrDefault(p.Id) ?? new PuzzleGlobalStats(), now, false)).ToList();
        var probabilities = model is null
            ? rows.Select(r => (float)ColdStartProbability(r)).ToList()
            : model.Predict(rows);

        var scored = candidates.Select((p, i) =>
            {
                var probability = probabilities[i];
                var learningValue = Math.Clamp(1 - Math.Abs(probability - TargetSuccess) / TargetSuccess, 0, 1);
                var weakness = Weakness(state, p);
                var novelty = state.FailedPuzzles.Contains(p.Id) ? 0.45 : 1.0;
                if (recentlyShown.Contains(p.Id))
                {
                    novelty *= 0.5;
                }

                var score = 0.45 * learningValue + 0.40 * weakness.Score + 0.15 * novelty;
                return new { Puzzle = p, Row = rows[i], Probability = (double)probability, Score = score, Weakness = weakness };
            })
            .OrderByDescending(x => x.Score)
            .Take(Math.Max(count, 3))
            .ToList();

        var contributions = model is null
            ? scored.Select(_ => new List<FeatureContributionDto>()).ToList()
            : ExplainBatch(model, scored.Select(s => (s.Row, s.Probability)).ToList());
        var algorithm = model is null ? null : await db.RecommenderModels.AsNoTracking().Where(m => m.Id == model.Id).Select(m => m.Algorithm).FirstAsync();
        var puzzleRows = await db.Puzzles.AsNoTracking().Where(p => scored.Select(s => s.Puzzle.Id).Contains(p.Id)).Select(PuzzleService.Details).ToListAsync();

        var results = new List<RecommendedPuzzleDto>();
        var logs = new List<RecommendationLog>();
        for (var i = 0; i < scored.Count; i++)
        {
            var s = scored[i];
            var expectedGain = (int)Math.Round(EloMath.PuzzleK * (1 - EloMath.Expected(state.PuzzleRating, s.Puzzle.Rating)));
            var reasons = new List<string> { s.Weakness.Sentence };
            reasons.Add(model is null
                ? L.T($"The personalized model is still being trained, so the chance of success ({s.Probability.ToString("P0", Culture)}) is estimated from the rating difference.")
                : L.T($"The model ({algorithm}, v{model.Version}) estimates a {s.Probability.ToString("P0", Culture)} chance that you solve it – the optimal learning zone is 55–75%."));
            reasons.AddRange(contributions[i].Take(2).Select(c => c.Contribution >= 0
                ? L.T($"{c.Label}: {FormatValue(c.Feature, c.Value)} → raises the chance by {Math.Abs(c.Contribution * 100):0} pp")
                : L.T($"{c.Label}: {FormatValue(c.Feature, c.Value)} → lowers the chance by {Math.Abs(c.Contribution * 100):0} pp")));
            reasons.Add(L.T($"Expected gain after a correct solution: +{expectedGain} ELO."));

            var log = new RecommendationLog
            {
                UserId = userId,
                PuzzleId = s.Puzzle.Id,
                RecommenderModelId = model?.Id,
                Score = Math.Round(s.Score, 4),
                PredictedSuccess = Math.Round(s.Probability, 4),
                Explanation = Truncate(s.Weakness.Headline + " | " + string.Join(" | ", reasons), 2000),
                CreatedAt = now
            };
            logs.Add(log);
            results.Add(new RecommendedPuzzleDto
            {
                Puzzle = PuzzleService.Finish(puzzleRows.Single(r => r.Id == s.Puzzle.Id)),
                Score = Math.Round(s.Score, 3),
                PredictedSuccess = Math.Round(s.Probability, 3),
                ExpectedRatingGain = expectedGain,
                Headline = s.Weakness.Headline,
                Reasons = reasons,
                Contributions = contributions[i],
                ModelVersion = model?.Version,
                IsColdStart = model is null
            });
        }

        db.RecommendationLogs.AddRange(logs);
        await db.SaveChangesAsync();
        var final = results.Select((r, i) => new RecommendedPuzzleDto
        {
            RecommendationLogId = logs[i].Id, Puzzle = r.Puzzle, Score = r.Score, PredictedSuccess = r.PredictedSuccess, ExpectedRatingGain = r.ExpectedRatingGain,
            Headline = r.Headline, Reasons = r.Reasons, Contributions = r.Contributions, ModelVersion = r.ModelVersion, IsColdStart = r.IsColdStart
        }).ToList();
        cache.Set(cacheKey, (IReadOnlyList<RecommendedPuzzleDto>)final, TimeSpan.FromMinutes(10));
        return final.Take(count).ToList();
    }

    public async Task<WeaknessProfileDto> GetWeaknessProfileAsync()
    {
        var (items, version) = await BuildWeaknessesAsync();
        return new WeaknessProfileDto { Items = items.Select(i => (WeaknessItemDto)i).ToList(), ModelVersion = version };
    }

    public async Task<IReadOnlyList<RecommendedContentDto>> GetContentRecommendationsAsync(int count)
    {
        count = Math.Clamp(count, 1, 20);
        var userId = currentUser.UserId;
        var (weaknesses, _) = await BuildWeaknessesAsync();
        var byTheme = weaknesses.Where(w => w.ThemeId.HasValue).ToDictionary(w => w.ThemeId!.Value);
        var byPhase = weaknesses.Where(w => w.Phase.HasValue).ToDictionary(w => w.Phase!.Value);
        var unlocked = currentUser.IsAdmin || await Premium.IsPremiumAsync(db, userId);
        var rating = await db.Users.Where(u => u.Id == userId).Select(u => u.Rating).SingleAsync();
        var userLevel = rating < 1200 ? DifficultyLevel.Beginner : rating < 1600 ? DifficultyLevel.Intermediate : rating < 2000 ? DifficultyLevel.Advanced : DifficultyLevel.Master;

        var videos = await db.VideoGuides.AsNoTracking().Where(v => v.IsActive)
            .OrderByDescending(v => v.ViewCount).Take(Paging.MaxPageSize * 2)
            .Select(v => new { v.Id, v.Title, Category = v.ContentCategory.Name, v.IsPremium, v.ThumbnailFileId, v.PuzzleThemeId, v.Phase, v.ViewCount })
            .ToListAsync();
        var courses = await db.Courses.AsNoTracking().Where(c => c.IsActive)
            .Where(c => c.Lessons.Count == 0 || c.Lessons.Any(l => !l.Progresses.Any(p => p.UserId == userId)))
            .Take(Paging.MaxPageSize * 2)
            .Select(c => new { c.Id, c.Title, Category = c.ContentCategory.Name, c.IsPremium, c.ImageFileId, c.PuzzleThemeId, c.Phase, c.Level })
            .ToListAsync();

        var items = new List<RecommendedContentDto>();
        foreach (var v in videos)
        {
            var match = BestMatch(v.PuzzleThemeId, v.Phase, byTheme, byPhase);
            if (match is null)
            {
                continue;
            }

            var score = 0.8 * match.Severity + 0.1 + 0.1 * Math.Min(1, Math.Log(1 + v.ViewCount) / 6);
            items.Add(new RecommendedContentDto
            {
                ContentType = "Video", Id = v.Id, Title = v.Title, CategoryName = v.Category, IsPremium = v.IsPremium, IsLocked = v.IsPremium && !unlocked,
                ImageFileId = v.ThumbnailFileId, Score = Math.Round(score, 3), Reason = ContentReason(match)
            });
        }

        foreach (var c in courses)
        {
            var match = BestMatch(c.PuzzleThemeId, c.Phase, byTheme, byPhase);
            if (match is null)
            {
                continue;
            }

            var levelDistance = Math.Abs((int)c.Level - (int)userLevel);
            var levelFit = levelDistance == 0 ? 1 : levelDistance == 1 ? 0.5 : 0;
            var score = 0.8 * match.Severity + 0.2 * levelFit;
            items.Add(new RecommendedContentDto
            {
                ContentType = "Course", Id = c.Id, Title = c.Title, CategoryName = c.Category, IsPremium = c.IsPremium, IsLocked = c.IsPremium && !unlocked,
                ImageFileId = c.ImageFileId, Score = Math.Round(score, 3),
                Reason = ContentReason(match) + (levelFit >= 1 ? L.T($" The course level matches your rating.") : string.Empty)
            });
        }

        return items.OrderByDescending(i => i.Score).Take(count).ToList();
    }

    private async Task<(List<WeaknessArea> Items, int? Version)> BuildWeaknessesAsync()
    {
        var userId = currentUser.UserId;
        var now = DateTime.UtcNow;
        var puzzles = await LearningDataLoader.LoadPuzzlesAsync(db);
        var state = await LearningDataLoader.LoadUserStateAsync(db, userId, puzzles);
        var stats = await LearningDataLoader.LoadPuzzleStatsAsync(db);
        var model = await modelStore.GetActiveAsync(db);

        var themeProbes = puzzles.Values.GroupBy(p => p.ThemeId).Select(g =>
        {
            var phase = g.GroupBy(p => p.Phase).OrderByDescending(x => x.Count()).First().Key;
            var themeStats = new PuzzleGlobalStats
            {
                Attempts = g.Sum(p => stats.GetValueOrDefault(p.Id)?.Attempts ?? 0) / Math.Max(1, g.Count()),
                Solved = g.Sum(p => stats.GetValueOrDefault(p.Id)?.Solved ?? 0) / Math.Max(1, g.Count())
            };
            var probe = new PuzzleMeta(0, state.PuzzleRating, g.Key, g.First().ThemeName, g.First().ThemeCode, phase, WeaknessTarget.None,
                (int)Math.Round(g.Average(p => p.SolutionLength)));
            return (Meta: probe, Row: state.BuildFeatures(probe, themeStats, now, false));
        }).ToList();

        var probabilities = model is null
            ? themeProbes.Select(t => (float)ColdStartProbability(t.Row)).ToList()
            : model.Predict(themeProbes.Select(t => t.Row).ToList());

        var items = new List<WeaknessArea>();
        for (var i = 0; i < themeProbes.Count; i++)
        {
            var meta = themeProbes[i].Meta;
            state.Themes.TryGetValue(meta.ThemeId, out var theme);
            var observed = theme is null ? double.NaN : theme.Solved / (double)theme.Attempts;
            var predicted = probabilities[i];
            var severity = Math.Clamp((0.8 - predicted) / 0.45, 0, 1);
            if (theme is { Attempts: >= 3 })
            {
                severity = 0.6 * severity + 0.4 * (1 - observed);
            }

            items.Add(new WeaknessArea
            {
                ThemeId = meta.ThemeId,
                Area = L.T($"Theme: {meta.ThemeName}"),
                PredictedSuccess = predicted,
                ObservedAccuracy = double.IsNaN(observed) ? 0 : observed,
                Severity = severity,
                Explanation = theme is null
                    ? L.T($"You have not practised the theme '{meta.ThemeName}' yet; the model estimates {predicted.ToString("P0", Culture)} success at your level.")
                    : L.T($"The model estimates {predicted.ToString("P0", Culture)} success in the theme '{meta.ThemeName}' (your actual success is {observed.ToString("P0", Culture)} in {theme.Attempts} attempts).")
            });
        }

        foreach (var phase in Enum.GetValues<GamePhase>())
        {
            var (accuracy, blunders, games) = state.PhaseStats(phase, false);
            if (games == 0)
            {
                continue;
            }

            items.Add(new WeaknessArea
            {
                Phase = phase,
                Area = L.T($"Phase: {PhaseName(phase)}"),
                PredictedSuccess = accuracy / 100,
                ObservedAccuracy = accuracy / 100,
                Severity = state.PhaseSeverity(phase),
                Explanation = L.T($"Your accuracy in {PhaseLocative(phase)} over the last {games} analysed games is {accuracy:0}% with {blunders:0.0} blunders per game.")
            });
        }

        return (items.OrderByDescending(x => x.Severity).ToList(), model?.Version);
    }

    private List<List<FeatureContributionDto>> ExplainBatch(LoadedModel model, IReadOnlyList<(PuzzleFeatureRow Row, double Probability)> items)
    {
        var perturbed = new List<PuzzleFeatureRow>(items.Count * FeatureCatalog.All.Count);
        foreach (var (row, _) in items)
        {
            foreach (var feature in FeatureCatalog.All)
            {
                var copy = row.Clone();
                feature.Set(copy, (float)model.Baseline.GetValueOrDefault(feature.Name, feature.Get(row)));
                perturbed.Add(copy);
            }
        }

        var predictions = model.Predict(perturbed);
        var result = new List<List<FeatureContributionDto>>();
        for (var i = 0; i < items.Count; i++)
        {
            var list = FeatureCatalog.All.Select((f, j) => new FeatureContributionDto
                {
                    Feature = f.Name,
                    Label = L.Text(f.Label),
                    Value = Math.Round(f.Get(items[i].Row), 3),
                    Contribution = Math.Round(items[i].Probability - predictions[i * FeatureCatalog.All.Count + j], 4)
                })
                .Where(c => Math.Abs(c.Contribution) >= 0.005)
                .OrderByDescending(c => Math.Abs(c.Contribution))
                .Take(5)
                .ToList();
            result.Add(list);
        }

        return result;
    }

    private static (double Score, string Sentence, string Headline) Weakness(UserLearningState state, PuzzleMeta puzzle)
    {
        state.Themes.TryGetValue(puzzle.ThemeId, out var theme);
        var rookEndgame = puzzle.ThemeCode == UserLearningState.RookEndgameCode;
        var (phaseAccuracy, _, games) = state.PhaseStats(puzzle.Phase, rookEndgame);
        var themeWeak = theme is null ? 0.35 : (1 - theme.Accuracy) * (0.5 + 0.5 * Math.Min(1, theme.Attempts / 8.0));
        var phaseWeak = games == 0 ? 0 : Math.Clamp((80 - phaseAccuracy) / 30.0, 0, 1);
        var tag = state.Severity(puzzle.Target);
        var score = 0.45 * themeWeak + 0.35 * phaseWeak + 0.20 * tag;

        if (puzzle.Target == WeaknessTarget.TimeTrouble && tag >= Math.Max(themeWeak, phaseWeak))
        {
            return (score, L.T($"In time trouble you make {state.TimeTroubleRate:0.0} blunders per game on average – this puzzle trains fast pattern recognition."),
                L.T($"Recommended because of mistakes in time trouble"));
        }

        if (phaseWeak >= themeWeak && games > 0)
        {
            FormattableString where = rookEndgame ? $"rook endgames" : PhaseLocative(puzzle.Phase);
            return (score, L.T($"Your accuracy in {where} over the last {games} analysed games is {phaseAccuracy:0}% (overall average {state.OverallAccuracy:0}%)."),
                L.T($"Chosen because of lower accuracy in {where} over the last {games} games"));
        }

        if (theme is null)
        {
            return (score, L.T($"You have not practised the theme '{puzzle.ThemeName}' yet – this puzzle widens your tactical repertoire."),
                L.T($"A new theme for you: {puzzle.ThemeName}"));
        }

        return (score, L.T($"In the theme '{puzzle.ThemeName}' you solve {(theme.Solved / (double)theme.Attempts).ToString("P0", Culture)} of the puzzles ({theme.Attempts} attempts)."),
            L.T($"Practice of a weaker theme: {puzzle.ThemeName}"));
    }

    private static double ColdStartProbability(PuzzleFeatureRow row) =>
        Math.Clamp(0.7 * EloMath.Expected(row.UserPuzzleRating, row.PuzzleRating) + 0.3 * row.ThemeAccuracy, 0.02, 0.98);

    private static WeaknessArea? BestMatch(int? themeId, GamePhase? phase, Dictionary<int, WeaknessArea> byTheme, Dictionary<GamePhase, WeaknessArea> byPhase)
    {
        var candidates = new List<WeaknessArea>();
        if (themeId.HasValue && byTheme.TryGetValue(themeId.Value, out var t))
        {
            candidates.Add(t);
        }

        if (phase.HasValue && byPhase.TryGetValue(phase.Value, out var p))
        {
            candidates.Add(p);
        }

        return candidates.OrderByDescending(c => c.Severity).FirstOrDefault();
    }

    private static string ContentReason(WeaknessArea area) => L.T($"Recommended because: {area.Explanation}");

    private static string FormatValue(string feature, double value)
    {
        var format = FeatureCatalog.Get(feature).Format;
        return format == "P0" ? value.ToString("P0", Culture) : value.ToString(format, Culture);
    }

    // FormattableString so that the enclosing sentence translates them with the right grammatical case.
    private static FormattableString PhaseName(GamePhase phase) => phase switch
    {
        GamePhase.Opening => $"opening",
        GamePhase.Middlegame => $"middlegame",
        _ => $"endgame"
    };

    private static FormattableString PhaseLocative(GamePhase phase) => phase switch
    {
        GamePhase.Opening => $"openings",
        GamePhase.Middlegame => $"the middlegame",
        _ => $"endgames"
    };

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private sealed class WeaknessArea
    {
        public int? ThemeId { get; init; }
        public GamePhase? Phase { get; init; }
        public required string Area { get; init; }
        public double PredictedSuccess { get; init; }
        public double ObservedAccuracy { get; init; }
        public double Severity { get; init; }
        public required string Explanation { get; init; }

        public static implicit operator WeaknessItemDto(WeaknessArea a) => new()
        {
            Area = a.Area, PredictedSuccess = Math.Round(a.PredictedSuccess, 3), ObservedAccuracy = Math.Round(a.ObservedAccuracy, 3),
            Severity = Math.Round(a.Severity, 3), Explanation = a.Explanation
        };
    }

}

public interface IRecommenderAdminService
{
    Task<PagedResult<RecommenderModelDto>> GetModelsAsync(BaseSearch search);
    Task<RecommenderModelDto> ActivateAsync(int id);
    Task RequestTrainingAsync();
    Task<RecommenderStatsDto> GetStatsAsync();
}

public sealed class RecommenderAdminService(
    CoachessDbContext db,
    ICurrentUserService currentUser,
    IMessagePublisher publisher,
    RecommenderModelStore modelStore) : IRecommenderAdminService
{
    public async Task<PagedResult<RecommenderModelDto>> GetModelsAsync(BaseSearch search)
    {
        var query = db.RecommenderModels.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(m => m.Algorithm.Contains(search.Search));
        }

        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(m => m.Version).Skip(search.Skip).Take(search.PageSize)
            .Select(m => new { m.Id, m.Version, m.Algorithm, m.TrainedAt, m.TrainingSamples, m.TestSamples, m.Auc, m.Accuracy, m.F1Score, m.LogLoss, m.BaselineAuc, m.IsActive, m.FeatureImportanceJson })
            .ToListAsync();
        var items = rows.Select(m => new RecommenderModelDto
        {
            Id = m.Id, Version = m.Version, Algorithm = m.Algorithm, TrainedAt = m.TrainedAt, TrainingSamples = m.TrainingSamples, TestSamples = m.TestSamples,
            Auc = m.Auc, Accuracy = m.Accuracy, F1Score = m.F1Score, LogLoss = m.LogLoss, BaselineAuc = m.BaselineAuc, IsActive = m.IsActive,
            FeatureImportance = (JsonSerializer.Deserialize<List<FeatureImportanceEntry>>(m.FeatureImportanceJson) ?? [])
                .Select(f => new FeatureImportanceDto { Feature = f.Feature, Label = L.Text(FeatureCatalog.Get(f.Feature).Label), AucDrop = f.AucDrop }).ToList()
        }).ToList();
        return new PagedResult<RecommenderModelDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<RecommenderModelDto> ActivateAsync(int id)
    {
        if (!await db.RecommenderModels.AnyAsync(m => m.Id == id))
        {
            throw new NotFoundException(L.T($"Model not found."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.RecommenderModels.Where(m => m.IsActive).ExecuteUpdateAsync(s => s.SetProperty(m => m.IsActive, false));
        await db.RecommenderModels.Where(m => m.Id == id).ExecuteUpdateAsync(s => s.SetProperty(m => m.IsActive, true));
        await transaction.CommitAsync();
        modelStore.Invalidate();
        var page = await GetModelsAsync(new BaseSearch { PageSize = Paging.MaxPageSize });
        return page.Items.FirstOrDefault(m => m.Id == id) ?? throw new NotFoundException(L.T($"Model not found."));
    }

    public Task RequestTrainingAsync() =>
        publisher.PublishAsync(QueueNames.RecommenderTraining, new RecommenderTrainingMessage { RequestedByUserId = currentUser.UserId, ActivateIfBetter = true });

    public async Task<RecommenderStatsDto> GetStatsAsync()
    {
        var since = DateTime.UtcNow.AddDays(-30);
        var shown = await db.RecommendationLogs.CountAsync(r => r.CreatedAt >= since);
        var attempted = await db.PuzzleAttempts.Where(a => a.CreatedAt >= since && a.RecommendationLogId != null)
            .GroupBy(a => 1).Select(g => new { Count = g.Count(), Solved = g.Count(a => a.Solved) }).FirstOrDefaultAsync();
        var other = await db.PuzzleAttempts.Where(a => a.CreatedAt >= since && a.RecommendationLogId == null)
            .GroupBy(a => 1).Select(g => new { Count = g.Count(), Solved = g.Count(a => a.Solved) }).FirstOrDefaultAsync();
        return new RecommenderStatsDto
        {
            RecommendationsShown = shown,
            RecommendationsAttempted = attempted?.Count ?? 0,
            AcceptanceRate = shown == 0 ? 0 : Math.Round((attempted?.Count ?? 0) * 100.0 / shown, 1),
            SolveRateOfRecommended = attempted is { Count: > 0 } ? Math.Round(attempted.Solved * 100.0 / attempted.Count, 1) : 0,
            SolveRateOfOther = other is { Count: > 0 } ? Math.Round(other.Solved * 100.0 / other.Count, 1) : 0
        };
    }
}
