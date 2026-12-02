using Coachess.Model.Enums;

namespace Coachess.Services.Database.Entities;

public class VideoGuide
{
    public int Id { get; set; }
    public string Title { get; set; } = null!;
    public string? Description { get; set; }
    public int ContentCategoryId { get; set; }
    public ContentCategory ContentCategory { get; set; } = null!;
    public int? CoachProfileId { get; set; }
    public CoachProfile? CoachProfile { get; set; }
    public string VideoUrl { get; set; } = null!;
    public int DurationMinutes { get; set; }
    public bool IsPremium { get; set; }
    public int? ThumbnailFileId { get; set; }
    public StoredFile? ThumbnailFile { get; set; }
    public int? PuzzleThemeId { get; set; }
    public PuzzleTheme? PuzzleTheme { get; set; }
    public GamePhase? Phase { get; set; }
    public bool IsActive { get; set; }
    public int ViewCount { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class Course
{
    public int Id { get; set; }
    public string Title { get; set; } = null!;
    public string? Description { get; set; }
    public int ContentCategoryId { get; set; }
    public ContentCategory ContentCategory { get; set; } = null!;
    public DifficultyLevel Level { get; set; }
    public bool IsPremium { get; set; }
    public int? CoachProfileId { get; set; }
    public CoachProfile? CoachProfile { get; set; }
    public int? ImageFileId { get; set; }
    public StoredFile? ImageFile { get; set; }
    public int? PuzzleThemeId { get; set; }
    public PuzzleTheme? PuzzleTheme { get; set; }
    public GamePhase? Phase { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public ICollection<CourseLesson> Lessons { get; set; } = [];
}

public class CourseLesson
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public int OrderNo { get; set; }
    public string Title { get; set; } = null!;
    public string Content { get; set; } = null!;
    public string? Fen { get; set; }
    public ICollection<LessonProgress> Progresses { get; set; } = [];
}

public class LessonProgress
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int CourseLessonId { get; set; }
    public CourseLesson CourseLesson { get; set; } = null!;
    public DateTime CompletedAt { get; set; }
}

public class Puzzle
{
    public int Id { get; set; }
    public string Title { get; set; } = null!;
    public string Fen { get; set; } = null!;
    public string SolutionMoves { get; set; } = null!;
    public int Rating { get; set; }
    public int PuzzleThemeId { get; set; }
    public PuzzleTheme PuzzleTheme { get; set; } = null!;
    public GamePhase Phase { get; set; }
    public WeaknessTarget TargetWeakness { get; set; }
    public string Goal { get; set; } = null!;
    public int? ClubId { get; set; }
    public Club? Club { get; set; }
    public bool IsActive { get; set; }
    public int? CreatedByUserId { get; set; }
    public User? CreatedByUser { get; set; }
    public DateTime CreatedAt { get; set; }
    public ICollection<PuzzleAttempt> Attempts { get; set; } = [];
}

public class PuzzleAttempt
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int PuzzleId { get; set; }
    public Puzzle Puzzle { get; set; } = null!;
    public bool Solved { get; set; }
    public int TimeSpentSeconds { get; set; }
    public int MistakesCount { get; set; }
    public PuzzleMode Mode { get; set; }
    public int UserRatingBefore { get; set; }
    public int UserRatingAfter { get; set; }
    public int UserGameRating { get; set; }
    public int? RecommendationLogId { get; set; }
    public RecommendationLog? RecommendationLog { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class Game
{
    public int Id { get; set; }
    public int? WhiteUserId { get; set; }
    public User? WhiteUser { get; set; }
    public int? BlackUserId { get; set; }
    public User? BlackUser { get; set; }
    public int TimeControlId { get; set; }
    public TimeControl TimeControl { get; set; } = null!;
    public bool IsRated { get; set; }
    public bool IsVsComputer { get; set; }
    public int? ComputerLevel { get; set; }
    public string MovesUci { get; set; } = string.Empty;
    public string MoveClocksMs { get; set; } = string.Empty;
    public long WhiteTimeMs { get; set; }
    public long BlackTimeMs { get; set; }
    public DateTime? LastMoveAt { get; set; }
    public GameStatus Status { get; set; }
    public GameResult Result { get; set; }
    public GameEndReason EndReason { get; set; }
    public int? WhiteRatingBefore { get; set; }
    public int? BlackRatingBefore { get; set; }
    public int? WhiteRatingChange { get; set; }
    public int? BlackRatingChange { get; set; }
    public AnalysisStatus AnalysisStatus { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
    public ICollection<GameAnalysis> Analyses { get; set; } = [];
}

public class GameAnalysis
{
    public int Id { get; set; }
    public int GameId { get; set; }
    public Game Game { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public double? OverallAccuracy { get; set; }
    public double? OpeningAccuracy { get; set; }
    public double? MiddlegameAccuracy { get; set; }
    public double? EndgameAccuracy { get; set; }
    public double? RookEndgameAccuracy { get; set; }
    public int OpeningBlunders { get; set; }
    public int MiddlegameBlunders { get; set; }
    public int EndgameBlunders { get; set; }
    public int TimeTroubleBlunders { get; set; }
    public int MovesAnalyzed { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class MatchmakingTicket
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int TimeControlId { get; set; }
    public TimeControl TimeControl { get; set; } = null!;
    public int Rating { get; set; }
    public MatchmakingStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? MatchedAt { get; set; }
    public int? GameId { get; set; }
    public Game? Game { get; set; }
}

public class RecommenderModel
{
    public int Id { get; set; }
    public int Version { get; set; }
    public string Algorithm { get; set; } = null!;
    public DateTime TrainedAt { get; set; }
    public int TrainingSamples { get; set; }
    public int TestSamples { get; set; }
    public double Auc { get; set; }
    public double Accuracy { get; set; }
    public double F1Score { get; set; }
    public double LogLoss { get; set; }
    public double BaselineAuc { get; set; }
    public string FeatureImportanceJson { get; set; } = null!;
    public string FeatureBaselineJson { get; set; } = null!;
    public byte[] ModelData { get; set; } = null!;
    public bool IsActive { get; set; }
    public int? TriggeredByUserId { get; set; }
    public User? TriggeredByUser { get; set; }
}

public class RecommendationLog
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int PuzzleId { get; set; }
    public Puzzle Puzzle { get; set; } = null!;
    public int? RecommenderModelId { get; set; }
    public RecommenderModel? RecommenderModel { get; set; }
    public double Score { get; set; }
    public double PredictedSuccess { get; set; }
    public string Explanation { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}
