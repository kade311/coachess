namespace Coachess.Model.Enums;

public enum VerificationStatus { Pending = 1, Approved = 2, Rejected = 3 }

public enum BookingStatus { Pending = 1, Confirmed = 2, Cancelled = 3, Completed = 4 }

public enum SessionFormat { VideoCall = 1, PgnAnalysis = 2 }

public enum GroupSessionStatus { Scheduled = 1, Completed = 2, Cancelled = 3 }

public enum DifficultyLevel { Beginner = 1, Intermediate = 2, Advanced = 3, Master = 4 }

public enum GamePhase { Opening = 1, Middlegame = 2, Endgame = 3 }

public enum WeaknessTarget { None = 0, Opening = 1, Middlegame = 2, Endgame = 3, Tactics = 4, TimeTrouble = 5 }

public enum PuzzleMode { Recommended = 1, Daily = 2, Custom = 3, Survival = 4, Rush = 5, Club = 6 }

public enum GameStatus { InProgress = 1, Finished = 2, Aborted = 3 }

public enum GameResult { None = 0, WhiteWins = 1, BlackWins = 2, Draw = 3 }

public enum GameEndReason { None = 0, Checkmate = 1, Resignation = 2, Timeout = 3, Stalemate = 4, DrawAgreement = 5, InsufficientMaterial = 6, Aborted = 7, FiftyMoveRule = 8 }

public enum AnalysisStatus { Pending = 1, Completed = 2, Failed = 3, NotRequested = 4 }

public enum TimeControlCategory { Bullet = 1, Blitz = 2, Rapid = 3, Classical = 4 }

public enum MatchmakingStatus { Searching = 1, Matched = 2, Cancelled = 3 }

public enum ChallengeStatus { Pending = 1, Accepted = 2, Declined = 3, Cancelled = 4 }

public enum FriendshipStatus { Pending = 1, Accepted = 2, Declined = 3 }

public enum ClubRole { Member = 1, Admin = 2 }

public enum TournamentStatus { Draft = 1, Open = 2, InProgress = 3, Completed = 4, Cancelled = 5 }

public enum PaymentPurpose { TrainingBooking = 1, GroupSession = 2, Tournament = 3, Subscription = 4 }

public enum PaymentStatus { Pending = 1, Succeeded = 2, Failed = 3, Refunded = 4, PartiallyRefunded = 5, Cancelled = 6 }

public enum PayoutStatus { NotApplicable = 0, Pending = 1, Paid = 2 }

public enum RefundStatus { Pending = 1, Succeeded = 2, Failed = 3 }

public enum SubscriptionInterval { Monthly = 1, Yearly = 2 }

public enum SubscriptionStatus { Pending = 1, Active = 2, Cancelled = 3, Expired = 4 }

public enum NotificationType { Booking = 1, Payment = 2, Verification = 3, Tournament = 4, Social = 5, Game = 6, System = 7, Club = 8 }

public enum FileCategory { Avatar = 1, CoachDocument = 2, ClubLogo = 3, PostImage = 4, Thumbnail = 5, CourseImage = 6, TournamentImage = 7 }

public enum AuditEntityType { TrainingBooking = 1, GroupEnrollment = 2, TournamentRegistration = 3, CoachVerification = 4, Payment = 5, Tournament = 6, GroupSession = 7, Subscription = 8 }
