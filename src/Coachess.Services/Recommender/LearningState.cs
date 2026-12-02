using Coachess.Model.Enums;
using Coachess.Services.Database;
using Microsoft.EntityFrameworkCore;

namespace Coachess.Services.Recommender;

public sealed record PuzzleMeta(int Id, int Rating, int ThemeId, string ThemeName, string? ThemeCode, GamePhase Phase, WeaknessTarget Target, int SolutionLength);

public sealed record AttemptRecord(int UserId, int PuzzleId, bool Solved, int TimeSpentSeconds, int Mistakes, PuzzleMode Mode, int RatingBefore, int GameRating, DateTime CreatedAt);

public sealed record AnalysisRecord(
    int UserId, DateTime CreatedAt, double? Overall, double? Opening, double? Middlegame, double? Endgame, double? RookEndgame,
    int OpeningBlunders, int MiddlegameBlunders, int EndgameBlunders, int TimeTroubleBlunders, int MovesAnalyzed);

public sealed class PuzzleGlobalStats
{
    public int Attempts { get; set; }
    public int Solved { get; set; }

    public float SuccessRate => (Solved + 1f) / (Attempts + 2f);
}

public sealed class ThemeState
{
    public int Attempts { get; set; }
    public int Solved { get; set; }
    public double SolveSecondsSum { get; set; }
    public int MistakesSum { get; set; }
    public DateTime LastPracticed { get; set; }

    public float Accuracy => (Solved + 1.5f) / (Attempts + 3f);
}

public sealed class UserLearningState
{
    public const string RookEndgameCode = "RookEndgame";
    public const double DefaultPhaseAccuracy = 70;
    private const int RecentWindow = 20;
    private const int GameWindow = 10;

    private readonly Queue<bool> _recent = new();
    private readonly LinkedList<AnalysisRecord> _games = new();

    public Dictionary<int, ThemeState> Themes { get; } = [];
    public HashSet<int> SolvedPuzzles { get; } = [];
    public HashSet<int> FailedPuzzles { get; } = [];
    public int PuzzleRating { get; set; } = 1200;
    public int GameRating { get; set; } = 1200;
    public int GamesAnalyzed { get; private set; }

    public float RecentAccuracy => (_recent.Count(x => x) + 1f) / (_recent.Count + 2f);

    public void ApplyAttempt(AttemptRecord attempt, PuzzleMeta puzzle, int ratingAfter)
    {
        if (!Themes.TryGetValue(puzzle.ThemeId, out var theme))
        {
            theme = new ThemeState();
            Themes[puzzle.ThemeId] = theme;
        }

        theme.Attempts++;
        theme.MistakesSum += attempt.Mistakes;
        theme.LastPracticed = attempt.CreatedAt;
        if (attempt.Solved)
        {
            theme.Solved++;
            theme.SolveSecondsSum += attempt.TimeSpentSeconds;
            SolvedPuzzles.Add(puzzle.Id);
            FailedPuzzles.Remove(puzzle.Id);
        }
        else if (!SolvedPuzzles.Contains(puzzle.Id))
        {
            FailedPuzzles.Add(puzzle.Id);
        }

        _recent.Enqueue(attempt.Solved);
        if (_recent.Count > RecentWindow)
        {
            _recent.Dequeue();
        }

        PuzzleRating = ratingAfter;
        GameRating = attempt.GameRating;
    }

    public void ApplyAnalysis(AnalysisRecord analysis)
    {
        GamesAnalyzed++;
        _games.AddLast(analysis);
        if (_games.Count > GameWindow)
        {
            _games.RemoveFirst();
        }
    }

    public (double Accuracy, double Blunders, int Games) PhaseStats(GamePhase phase, bool rookEndgame)
    {
        var accuracies = new List<(double Value, int Weight)>();
        var blunders = 0;
        foreach (var g in _games)
        {
            var value = phase switch
            {
                GamePhase.Opening => g.Opening,
                GamePhase.Middlegame => g.Middlegame,
                _ => rookEndgame && g.RookEndgame.HasValue ? g.RookEndgame : g.Endgame
            };
            if (value.HasValue)
            {
                accuracies.Add((value.Value, Math.Max(1, g.MovesAnalyzed)));
            }

            blunders += phase switch
            {
                GamePhase.Opening => g.OpeningBlunders,
                GamePhase.Middlegame => g.MiddlegameBlunders,
                _ => g.EndgameBlunders
            };
        }

        var accuracy = accuracies.Count == 0 ? DefaultPhaseAccuracy : accuracies.Sum(a => a.Value * a.Weight) / accuracies.Sum(a => a.Weight);
        return (accuracy, _games.Count == 0 ? 0 : (double)blunders / _games.Count, accuracies.Count);
    }

    public double TimeTroubleRate => _games.Count == 0 ? 0 : _games.Average(g => g.TimeTroubleBlunders);

    public double OverallAccuracy => _games.Where(g => g.Overall.HasValue).Select(g => g.Overall!.Value).DefaultIfEmpty(DefaultPhaseAccuracy).Average();

    public double Severity(WeaknessTarget target)
    {
        return target switch
        {
            WeaknessTarget.Opening => PhaseSeverity(GamePhase.Opening),
            WeaknessTarget.Middlegame => PhaseSeverity(GamePhase.Middlegame),
            WeaknessTarget.Endgame => PhaseSeverity(GamePhase.Endgame),
            WeaknessTarget.Tactics => Math.Clamp((0.8 - RecentAccuracy) / 0.5, 0, 1),
            WeaknessTarget.TimeTrouble => Math.Clamp(TimeTroubleRate / 2.0, 0, 1),
            _ => 0
        };
    }

    public double PhaseSeverity(GamePhase phase, bool rookEndgame = false)
    {
        var (accuracy, _, games) = PhaseStats(phase, rookEndgame);
        return games == 0 ? 0 : Math.Clamp((80 - accuracy) / 30.0, 0, 1);
    }

    public PuzzleFeatureRow BuildFeatures(PuzzleMeta puzzle, PuzzleGlobalStats stats, DateTime at, bool timedMode)
    {
        Themes.TryGetValue(puzzle.ThemeId, out var theme);
        var rookEndgame = puzzle.ThemeCode == RookEndgameCode;
        var (phaseAccuracy, phaseBlunders, _) = PhaseStats(puzzle.Phase, rookEndgame);
        return new PuzzleFeatureRow
        {
            UserPuzzleRating = PuzzleRating,
            UserGameRating = GameRating,
            PuzzleRating = puzzle.Rating,
            RatingGap = puzzle.Rating - PuzzleRating,
            ThemeAccuracy = theme?.Accuracy ?? 0.5f,
            ThemeAttemptsLog = (float)Math.Log(1 + (theme?.Attempts ?? 0)),
            ThemeAvgSolveSeconds = theme is { Solved: > 0 } ? (float)Math.Min(300, theme.SolveSecondsSum / theme.Solved) : 60f,
            ThemeMistakeRate = theme is { Attempts: > 0 } ? (float)theme.MistakesSum / theme.Attempts : 0.5f,
            DaysSinceThemePractice = theme is null ? 60f : (float)Math.Min(60, (at - theme.LastPracticed).TotalDays),
            RecentPuzzleAccuracy = RecentAccuracy,
            PhaseGameAccuracy = (float)phaseAccuracy,
            PhaseBlunderRate = (float)phaseBlunders,
            TimeTroubleBlunderRate = (float)TimeTroubleRate,
            OverallGameAccuracy = (float)OverallAccuracy,
            GamesAnalyzedLog = (float)Math.Log(1 + GamesAnalyzed),
            PuzzleSuccessRate = stats.SuccessRate,
            PuzzlePopularityLog = (float)Math.Log(1 + stats.Attempts),
            SolutionLength = puzzle.SolutionLength,
            WeaknessTagMatch = (float)Severity(puzzle.Target),
            TimedMode = timedMode ? 1f : 0f
        };
    }
}

public static class LearningDataLoader
{
    public static async Task<Dictionary<int, PuzzleMeta>> LoadPuzzlesAsync(CoachessDbContext db, CancellationToken ct = default) =>
        (await db.Puzzles.AsNoTracking()
            .Select(p => new { p.Id, p.Rating, p.PuzzleThemeId, ThemeName = p.PuzzleTheme.Name, p.PuzzleTheme.Code, p.Phase, p.TargetWeakness, p.SolutionMoves })
            .ToListAsync(ct))
        .ToDictionary(p => p.Id, p => new PuzzleMeta(p.Id, p.Rating, p.PuzzleThemeId, p.ThemeName, p.Code, p.Phase, p.TargetWeakness,
            (p.SolutionMoves.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length + 1) / 2));

    public static IQueryable<AttemptRecord> Attempts(CoachessDbContext db, int? userId = null) =>
        db.PuzzleAttempts.AsNoTracking().Where(a => userId == null || a.UserId == userId).OrderBy(a => a.CreatedAt).ThenBy(a => a.Id)
            .Select(a => new AttemptRecord(a.UserId, a.PuzzleId, a.Solved, a.TimeSpentSeconds, a.MistakesCount, a.Mode, a.UserRatingBefore, a.UserGameRating, a.CreatedAt));

    public static IQueryable<AnalysisRecord> Analyses(CoachessDbContext db, int? userId = null) =>
        db.GameAnalyses.AsNoTracking().Where(a => userId == null || a.UserId == userId).OrderBy(a => a.CreatedAt)
            .Select(a => new AnalysisRecord(a.UserId, a.CreatedAt, a.OverallAccuracy, a.OpeningAccuracy, a.MiddlegameAccuracy, a.EndgameAccuracy, a.RookEndgameAccuracy,
                a.OpeningBlunders, a.MiddlegameBlunders, a.EndgameBlunders, a.TimeTroubleBlunders, a.MovesAnalyzed));

    public static async Task<UserLearningState> LoadUserStateAsync(CoachessDbContext db, int userId, IReadOnlyDictionary<int, PuzzleMeta> puzzles, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => new { u.PuzzleRating, u.Rating }).SingleAsync(ct);
        var attempts = await Attempts(db, userId).ToListAsync(ct);
        var analyses = await Analyses(db, userId).ToListAsync(ct);
        var state = new UserLearningState();
        foreach (var analysis in analyses)
        {
            state.ApplyAnalysis(analysis);
        }

        foreach (var attempt in attempts)
        {
            if (puzzles.TryGetValue(attempt.PuzzleId, out var meta))
            {
                state.ApplyAttempt(attempt, meta, attempt.RatingBefore);
            }
        }

        state.PuzzleRating = user.PuzzleRating;
        state.GameRating = user.Rating;
        return state;
    }

    public static async Task<Dictionary<int, PuzzleGlobalStats>> LoadPuzzleStatsAsync(CoachessDbContext db, CancellationToken ct = default) =>
        (await db.PuzzleAttempts.AsNoTracking().GroupBy(a => a.PuzzleId)
            .Select(g => new { g.Key, Attempts = g.Count(), Solved = g.Count(a => a.Solved) }).ToListAsync(ct))
        .ToDictionary(x => x.Key, x => new PuzzleGlobalStats { Attempts = x.Attempts, Solved = x.Solved });
}
