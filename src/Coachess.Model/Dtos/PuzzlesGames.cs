using System.ComponentModel.DataAnnotations;
using Coachess.Model.Common;
using Coachess.Model.Enums;

namespace Coachess.Model.Dtos;

public class PuzzleListItemDto
{
    public int Id { get; init; }
    public required string Title { get; init; }
    public required string Fen { get; init; }
    public int Rating { get; init; }
    public int PuzzleThemeId { get; init; }
    public required string ThemeName { get; init; }
    public GamePhase Phase { get; init; }
    public WeaknessTarget TargetWeakness { get; init; }
    public bool IsActive { get; init; }
    public int AttemptCount { get; init; }
    public double SuccessRate { get; init; }
    public string? ClubName { get; init; }
}

public class PuzzleDto : PuzzleListItemDto
{
    public required string Goal { get; init; }
    public required IReadOnlyList<string> SolutionMoves { get; init; }
    public int? ClubId { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class PuzzleSearch : BaseSearch
{
    public int? PuzzleThemeId { get; set; }
    public GamePhase? Phase { get; set; }
    public int? MinRating { get; set; }
    public int? MaxRating { get; set; }
    public bool? IsActive { get; set; }
    public int? ClubId { get; set; }
}

public class PuzzleUpsertRequest
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(120, MinimumLength = 3, ErrorMessage = "The name must have between 3 and 120 characters.")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "FEN is required.")]
    [RegularExpression(@"^([pnbrqkPNBRQK1-8]{1,8}/){7}[pnbrqkPNBRQK1-8]{1,8} [wb] (-|[KQkq]{1,4}) (-|[a-h][36]) \d+ \d+$", ErrorMessage = "FEN must be in the standard format, e.g. 6k1/5ppp/8/8/8/8/5PPP/3R2K1 w - - 0 1.")]
    public string Fen { get; set; } = string.Empty;

    [Required(ErrorMessage = "Solution is required.")]
    [RegularExpression(@"^([a-h][1-8][a-h][1-8][qrbn]?)( [a-h][1-8][a-h][1-8][qrbn]?)*$", ErrorMessage = "Enter the solution as UCI moves separated by spaces, e.g. d1d8 or e2e4 e7e5 g1f3.")]
    public string SolutionMoves { get; set; } = string.Empty;

    [Range(400, 3000, ErrorMessage = "ELO difficulty must be between 400 and 3000.")]
    public int Rating { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Choose a theme from the list.")]
    public int PuzzleThemeId { get; set; }

    [EnumDataType(typeof(GamePhase), ErrorMessage = "Choose a game phase.")]
    public GamePhase Phase { get; set; }

    [EnumDataType(typeof(WeaknessTarget), ErrorMessage = "Choose the targeted weakness for the recommender.")]
    public WeaknessTarget TargetWeakness { get; set; }

    [Required(ErrorMessage = "The puzzle goal is required.")]
    [StringLength(200, MinimumLength = 5, ErrorMessage = "The goal must have between 5 and 200 characters.")]
    public string Goal { get; set; } = string.Empty;

    public int? ClubId { get; set; }

    public bool IsActive { get; set; } = true;
}

public class PuzzleAttemptRequest
{
    public bool Solved { get; set; }

    [Range(1, 3600, ErrorMessage = "Solving time must be between 1 and 3600 seconds.")]
    public int TimeSpentSeconds { get; set; }

    [Range(0, 50, ErrorMessage = "The number of mistakes must be between 0 and 50.")]
    public int MistakesCount { get; set; }

    [EnumDataType(typeof(PuzzleMode), ErrorMessage = "Unknown solving mode.")]
    public PuzzleMode Mode { get; set; }

    public int? RecommendationLogId { get; set; }
}

public class PuzzleAttemptResultDto
{
    public bool Solved { get; init; }
    public int RatingBefore { get; init; }
    public int RatingAfter { get; init; }
    public int RatingChange { get; init; }
    public int CurrentStreakDays { get; init; }
    public int RemainingFreeAttemptsToday { get; init; }
}

public class PuzzleStatsDto
{
    public int PuzzleRating { get; init; }
    public int CurrentStreakDays { get; init; }
    public int BestStreakDays { get; init; }
    public int SolvedToday { get; init; }
    public int RemainingFreeAttemptsToday { get; init; }
    public bool IsPremium { get; init; }
    public int TotalSolved { get; init; }
    public double OverallAccuracy { get; init; }
    public IReadOnlyList<ThemeAccuracyDto> Themes { get; init; } = [];
}

public class ThemeAccuracyDto
{
    public required string ThemeName { get; init; }
    public int Attempts { get; init; }
    public double Accuracy { get; init; }
}

public class PuzzleBatchRequest
{
    public PuzzleMode Mode { get; set; }
    public int? PuzzleThemeId { get; set; }
    public int? MinRating { get; set; }
    public int? MaxRating { get; set; }
    [Range(1, 50, ErrorMessage = "The number of puzzles must be between 1 and 50.")]
    public int Count { get; set; } = 20;
}

public class RecommendedPuzzleDto
{
    public int RecommendationLogId { get; init; }
    public required PuzzleDto Puzzle { get; init; }
    public double Score { get; init; }
    public double PredictedSuccess { get; init; }
    public int ExpectedRatingGain { get; init; }
    public required string Headline { get; init; }
    public IReadOnlyList<string> Reasons { get; init; } = [];
    public IReadOnlyList<FeatureContributionDto> Contributions { get; init; } = [];
    public int? ModelVersion { get; init; }
    public bool IsColdStart { get; init; }
}

public class FeatureContributionDto
{
    public required string Feature { get; init; }
    public required string Label { get; init; }
    public double Value { get; init; }
    public double Contribution { get; init; }
}

public class RecommendedContentDto
{
    public required string ContentType { get; init; }
    public int Id { get; init; }
    public required string Title { get; init; }
    public required string CategoryName { get; init; }
    public bool IsPremium { get; init; }
    public bool IsLocked { get; init; }
    public int? ImageFileId { get; init; }
    public double Score { get; init; }
    public required string Reason { get; init; }
}

public class WeaknessProfileDto
{
    public IReadOnlyList<WeaknessItemDto> Items { get; init; } = [];
    public int? ModelVersion { get; init; }
}

public class WeaknessItemDto
{
    public required string Area { get; init; }
    public double PredictedSuccess { get; init; }
    public double ObservedAccuracy { get; init; }
    public double Severity { get; init; }
    public required string Explanation { get; init; }
}

public class RecommenderModelDto
{
    public int Id { get; init; }
    public int Version { get; init; }
    public required string Algorithm { get; init; }
    public DateTime TrainedAt { get; init; }
    public int TrainingSamples { get; init; }
    public int TestSamples { get; init; }
    public double Auc { get; init; }
    public double Accuracy { get; init; }
    public double F1Score { get; init; }
    public double LogLoss { get; init; }
    public double BaselineAuc { get; init; }
    public bool IsActive { get; init; }
    public IReadOnlyList<FeatureImportanceDto> FeatureImportance { get; init; } = [];
}

public class FeatureImportanceDto
{
    public required string Feature { get; init; }
    public required string Label { get; init; }
    public double AucDrop { get; init; }
}

public class RecommenderStatsDto
{
    public int RecommendationsShown { get; init; }
    public int RecommendationsAttempted { get; init; }
    public double AcceptanceRate { get; init; }
    public double SolveRateOfRecommended { get; init; }
    public double SolveRateOfOther { get; init; }
}

public class GameDto
{
    public int Id { get; init; }
    public int? WhiteUserId { get; init; }
    public int? BlackUserId { get; init; }
    public required string WhiteName { get; init; }
    public required string BlackName { get; init; }
    public int? WhiteRating { get; init; }
    public int? BlackRating { get; init; }
    public required string TimeControlName { get; init; }
    public int BaseMinutes { get; init; }
    public int IncrementSeconds { get; init; }
    public bool IsRated { get; init; }
    public bool IsVsComputer { get; init; }
    public int? ComputerLevel { get; init; }
    public IReadOnlyList<string> Moves { get; init; } = [];
    public long WhiteTimeMs { get; init; }
    public long BlackTimeMs { get; init; }
    public DateTime? LastMoveAt { get; init; }
    public GameStatus Status { get; init; }
    public GameResult Result { get; init; }
    public GameEndReason EndReason { get; init; }
    public int? WhiteRatingChange { get; init; }
    public int? BlackRatingChange { get; init; }
    public AnalysisStatus AnalysisStatus { get; init; }
    public DateTime StartedAt { get; init; }
    public DateTime? EndedAt { get; init; }
    public DateTime ServerTime { get; init; }
}

public class GameListItemDto
{
    public int Id { get; init; }
    public required string OpponentName { get; init; }
    public required string MyColor { get; init; }
    public required string TimeControlName { get; init; }
    public GameStatus Status { get; init; }
    public GameResult Result { get; init; }
    public required string Outcome { get; init; }
    public int? RatingChange { get; init; }
    public AnalysisStatus AnalysisStatus { get; init; }
    public DateTime StartedAt { get; init; }
}

public class GameSearch : BaseSearch
{
    public GameStatus? Status { get; set; }
}

public class GameAnalysisDto
{
    public int GameId { get; init; }
    public double? OverallAccuracy { get; init; }
    public double? OpeningAccuracy { get; init; }
    public double? MiddlegameAccuracy { get; init; }
    public double? EndgameAccuracy { get; init; }
    public double? RookEndgameAccuracy { get; init; }
    public int OpeningBlunders { get; init; }
    public int MiddlegameBlunders { get; init; }
    public int EndgameBlunders { get; init; }
    public int TimeTroubleBlunders { get; init; }
    public int MovesAnalyzed { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class MakeMoveRequest
{
    [Required(ErrorMessage = "A move is required.")]
    [RegularExpression("^[a-h][1-8][a-h][1-8][qrbn]?$", ErrorMessage = "The move must be in UCI format, e.g. e2e4 or e7e8q.")]
    public string Move { get; set; } = string.Empty;

    public GameEndReason ClaimedEnd { get; set; }
}

public class ComputerGameRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Choose a time control.")]
    public int TimeControlId { get; set; }

    [Range(1, 5, ErrorMessage = "Computer strength must be between 1 and 5.")]
    public int Level { get; set; }

    public bool PlayAsWhite { get; set; } = true;

    [Required(ErrorMessage = "Moves are required.")]
    [RegularExpression(@"^([a-h][1-8][a-h][1-8][qrbn]?)( [a-h][1-8][a-h][1-8][qrbn]?)*$", ErrorMessage = "Moves must be UCI moves separated by spaces.")]
    public string Moves { get; set; } = string.Empty;

    [EnumDataType(typeof(GameResult), ErrorMessage = "Unknown result.")]
    public GameResult Result { get; set; }

    [EnumDataType(typeof(GameEndReason), ErrorMessage = "Unknown end reason.")]
    public GameEndReason EndReason { get; set; }

    [Required(ErrorMessage = "Move times are required.")]
    public string MoveClocksMs { get; set; } = string.Empty;
}

public class MatchmakingRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Choose a time control.")]
    public int TimeControlId { get; set; }
}

public class MatchmakingTicketDto
{
    public int Id { get; init; }
    public MatchmakingStatus Status { get; init; }
    public required string TimeControlName { get; init; }
    public int RatingRangeMin { get; init; }
    public int RatingRangeMax { get; init; }
    public int WaitingSeconds { get; init; }
    public int? GameId { get; init; }
}
