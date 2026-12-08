using Coachess.Model.Enums;

namespace Coachess.Services.Database.Entities;

public class User
{
    public int Id { get; set; }
    public string FirstName { get; set; } = null!;
    public string LastName { get; set; } = null!;
    public string Username { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string? PhoneNumber { get; set; }
    public int? CountryId { get; set; }
    public Country? Country { get; set; }
    public string PasswordHash { get; set; } = null!;
    public string? Bio { get; set; }
    public int Rating { get; set; }
    public int PuzzleRating { get; set; }
    public int? ProfileImageId { get; set; }
    public StoredFile? ProfileImage { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public ICollection<UserRole> UserRoles { get; set; } = [];
    public CoachProfile? CoachProfile { get; set; }
    public ICollection<Subscription> Subscriptions { get; set; } = [];

    public string FullName => FirstName + " " + LastName;
}

public class StoredFile
{
    public int Id { get; set; }
    public string FileName { get; set; } = null!;
    public string ContentType { get; set; } = null!;
    public long SizeBytes { get; set; }
    public byte[] Data { get; set; } = null!;
    public FileCategory Category { get; set; }
    public int? OwnerUserId { get; set; }
    public User? OwnerUser { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class RevokedToken
{
    public int Id { get; set; }
    public string Jti { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public DateTime ExpiresAt { get; set; }
    public DateTime RevokedAt { get; set; }
}

public class PasswordResetToken
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public string CodeHash { get; set; } = null!;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public int FailedAttempts { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class Notification
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string Message { get; set; } = null!;
    /// <summary>Bosnian version of the title (the app can be switched between English and Bosnian).</summary>
    public string? TitleBs { get; set; }
    public string? MessageBs { get; set; }
    public NotificationType Type { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
}

public class StatusAuditLog
{
    public int Id { get; set; }
    public AuditEntityType EntityType { get; set; }
    public int EntityId { get; set; }
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = null!;
    public int? ChangedByUserId { get; set; }
    public User? ChangedByUser { get; set; }
    public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class CoachProfile
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int? FideTitleId { get; set; }
    public FideTitle? FideTitle { get; set; }
    public string? FideId { get; set; }
    public int FideRating { get; set; }
    public int YearsExperience { get; set; }
    public int SpecializationId { get; set; }
    public Specialization Specialization { get; set; } = null!;
    public string Biography { get; set; } = null!;
    public string? Methodology { get; set; }
    public string? CompetitiveExperience { get; set; }
    public long SessionPriceCents { get; set; }
    public VerificationStatus VerificationStatus { get; set; }
    public DateTime SubmittedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public int? ReviewedByUserId { get; set; }
    public User? ReviewedByUser { get; set; }
    public string? RejectionReason { get; set; }
    public ICollection<CoachDocument> Documents { get; set; } = [];
    public ICollection<CoachAvailability> Availabilities { get; set; } = [];
    public ICollection<TrainingBooking> Bookings { get; set; } = [];
    public ICollection<GroupSession> GroupSessions { get; set; } = [];
    public ICollection<Review> Reviews { get; set; } = [];
    public ICollection<VideoGuide> VideoGuides { get; set; } = [];
}

public class CoachDocument
{
    public int Id { get; set; }
    public int CoachProfileId { get; set; }
    public CoachProfile CoachProfile { get; set; } = null!;
    public int DocumentTypeId { get; set; }
    public DocumentType DocumentType { get; set; } = null!;
    public int StoredFileId { get; set; }
    public StoredFile StoredFile { get; set; } = null!;
    public DateTime UploadedAt { get; set; }
}

public class CoachAvailability
{
    public int Id { get; set; }
    public int CoachProfileId { get; set; }
    public CoachProfile CoachProfile { get; set; } = null!;
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
}

public class TrainingBooking
{
    public int Id { get; set; }
    public int CoachProfileId { get; set; }
    public CoachProfile CoachProfile { get; set; } = null!;
    public int StudentUserId { get; set; }
    public User StudentUser { get; set; } = null!;
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public int DurationMinutes { get; set; }
    public SessionFormat Format { get; set; }
    public string? Focus { get; set; }
    public string? PgnText { get; set; }
    public string? CoachFeedback { get; set; }
    public long PriceCents { get; set; }
    public BookingStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public int? CancelledByUserId { get; set; }
    public User? CancelledByUser { get; set; }
    public string? CancellationReason { get; set; }
    public ICollection<Payment> Payments { get; set; } = [];
}

public class GroupSession
{
    public int Id { get; set; }
    public int CoachProfileId { get; set; }
    public CoachProfile CoachProfile { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string? Description { get; set; }
    public DifficultyLevel Level { get; set; }
    public DateTime StartsAt { get; set; }
    public int DurationMinutes { get; set; }
    public int Capacity { get; set; }
    public long PricePerSeatCents { get; set; }
    public GroupSessionStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public ICollection<GroupSessionEnrollment> Enrollments { get; set; } = [];
}

public class GroupSessionEnrollment
{
    public int Id { get; set; }
    public int GroupSessionId { get; set; }
    public GroupSession GroupSession { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public long PriceCents { get; set; }
    public BookingStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public int? CancelledByUserId { get; set; }
    public User? CancelledByUser { get; set; }
    public string? CancellationReason { get; set; }
    public ICollection<Payment> Payments { get; set; } = [];
}

public class Review
{
    public int Id { get; set; }
    public int CoachProfileId { get; set; }
    public CoachProfile CoachProfile { get; set; } = null!;
    public int AuthorUserId { get; set; }
    public User AuthorUser { get; set; } = null!;
    public int Rating { get; set; }
    public string Comment { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}
