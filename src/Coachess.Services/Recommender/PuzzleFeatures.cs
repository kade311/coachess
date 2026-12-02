using Microsoft.ML.Data;

namespace Coachess.Services.Recommender;

public sealed class PuzzleFeatureRow
{
    public float UserPuzzleRating { get; set; }
    public float UserGameRating { get; set; }
    public float PuzzleRating { get; set; }
    public float RatingGap { get; set; }
    public float ThemeAccuracy { get; set; }
    public float ThemeAttemptsLog { get; set; }
    public float ThemeAvgSolveSeconds { get; set; }
    public float ThemeMistakeRate { get; set; }
    public float DaysSinceThemePractice { get; set; }
    public float RecentPuzzleAccuracy { get; set; }
    public float PhaseGameAccuracy { get; set; }
    public float PhaseBlunderRate { get; set; }
    public float TimeTroubleBlunderRate { get; set; }
    public float OverallGameAccuracy { get; set; }
    public float GamesAnalyzedLog { get; set; }
    public float PuzzleSuccessRate { get; set; }
    public float PuzzlePopularityLog { get; set; }
    public float SolutionLength { get; set; }
    public float WeaknessTagMatch { get; set; }
    public float TimedMode { get; set; }

    public bool Label { get; set; }

    public PuzzleFeatureRow Clone() => (PuzzleFeatureRow)MemberwiseClone();
}

public sealed class PuzzlePrediction
{
    [ColumnName("PredictedLabel")]
    public bool PredictedLabel { get; set; }

    public float Probability { get; set; }

    public float Score { get; set; }
}

public static class FeatureCatalog
{
    public sealed record FeatureInfo(string Name, string Label, Func<PuzzleFeatureRow, float> Get, Action<PuzzleFeatureRow, float> Set, string Format);

    public static readonly IReadOnlyList<FeatureInfo> All =
    [
        new(nameof(PuzzleFeatureRow.UserPuzzleRating), "Tvoj puzzle rejting", r => r.UserPuzzleRating, (r, v) => r.UserPuzzleRating = v, "0"),
        new(nameof(PuzzleFeatureRow.UserGameRating), "Tvoj ELO u partijama", r => r.UserGameRating, (r, v) => r.UserGameRating = v, "0"),
        new(nameof(PuzzleFeatureRow.PuzzleRating), "ELO težina zagonetke", r => r.PuzzleRating, (r, v) => r.PuzzleRating = v, "0"),
        new(nameof(PuzzleFeatureRow.RatingGap), "Razlika težine i tvog rejtinga", r => r.RatingGap, (r, v) => r.RatingGap = v, "+0;-0"),
        new(nameof(PuzzleFeatureRow.ThemeAccuracy), "Tvoja uspješnost u ovom motivu", r => r.ThemeAccuracy, (r, v) => r.ThemeAccuracy = v, "P0"),
        new(nameof(PuzzleFeatureRow.ThemeAttemptsLog), "Iskustvo sa ovim motivom", r => r.ThemeAttemptsLog, (r, v) => r.ThemeAttemptsLog = v, "0.0"),
        new(nameof(PuzzleFeatureRow.ThemeAvgSolveSeconds), "Prosječno vrijeme rješavanja motiva (s)", r => r.ThemeAvgSolveSeconds, (r, v) => r.ThemeAvgSolveSeconds = v, "0"),
        new(nameof(PuzzleFeatureRow.ThemeMistakeRate), "Prosječan broj grešaka u motivu", r => r.ThemeMistakeRate, (r, v) => r.ThemeMistakeRate = v, "0.0"),
        new(nameof(PuzzleFeatureRow.DaysSinceThemePractice), "Dana od zadnjeg vježbanja motiva", r => r.DaysSinceThemePractice, (r, v) => r.DaysSinceThemePractice = v, "0"),
        new(nameof(PuzzleFeatureRow.RecentPuzzleAccuracy), "Uspješnost u zadnjih 20 zagonetki", r => r.RecentPuzzleAccuracy, (r, v) => r.RecentPuzzleAccuracy = v, "P0"),
        new(nameof(PuzzleFeatureRow.PhaseGameAccuracy), "Preciznost u ovoj fazi igre (partije)", r => r.PhaseGameAccuracy, (r, v) => r.PhaseGameAccuracy = v, "0'%'"),
        new(nameof(PuzzleFeatureRow.PhaseBlunderRate), "Grube greške po partiji u ovoj fazi", r => r.PhaseBlunderRate, (r, v) => r.PhaseBlunderRate = v, "0.0"),
        new(nameof(PuzzleFeatureRow.TimeTroubleBlunderRate), "Greške u vremenskoj oskudici po partiji", r => r.TimeTroubleBlunderRate, (r, v) => r.TimeTroubleBlunderRate = v, "0.0"),
        new(nameof(PuzzleFeatureRow.OverallGameAccuracy), "Ukupna preciznost u partijama", r => r.OverallGameAccuracy, (r, v) => r.OverallGameAccuracy = v, "0'%'"),
        new(nameof(PuzzleFeatureRow.GamesAnalyzedLog), "Broj analiziranih partija", r => r.GamesAnalyzedLog, (r, v) => r.GamesAnalyzedLog = v, "0.0"),
        new(nameof(PuzzleFeatureRow.PuzzleSuccessRate), "Globalna stopa rješavanja zagonetke", r => r.PuzzleSuccessRate, (r, v) => r.PuzzleSuccessRate = v, "P0"),
        new(nameof(PuzzleFeatureRow.PuzzlePopularityLog), "Popularnost zagonetke", r => r.PuzzlePopularityLog, (r, v) => r.PuzzlePopularityLog = v, "0.0"),
        new(nameof(PuzzleFeatureRow.SolutionLength), "Dužina rješenja (potezi)", r => r.SolutionLength, (r, v) => r.SolutionLength = v, "0"),
        new(nameof(PuzzleFeatureRow.WeaknessTagMatch), "Poklapanje sa tvojom slabošću", r => r.WeaknessTagMatch, (r, v) => r.WeaknessTagMatch = v, "P0"),
        new(nameof(PuzzleFeatureRow.TimedMode), "Rješavanje na vrijeme (Rush/Survival)", r => r.TimedMode, (r, v) => r.TimedMode = v, "0")
    ];

    public static readonly string[] Names = All.Select(f => f.Name).ToArray();

    public static FeatureInfo Get(string name) => All.First(f => f.Name == name);
}
