using System.ComponentModel.DataAnnotations;
using Coachess.Model.Common;
using Coachess.Model.Enums;

namespace Coachess.Model.Dtos;

public class CoachListItemDto
{
    public int Id { get; init; }
    public int UserId { get; init; }
    public required string FullName { get; init; }
    public string? FideTitleCode { get; init; }
    public string? FideTitleName { get; init; }
    public int FideRating { get; init; }
    public required string SpecializationName { get; init; }
    public double AverageRating { get; init; }
    public int ReviewCount { get; init; }
    public int StudentCount { get; init; }
    public long SessionPriceCents { get; init; }
    public int? ProfileImageId { get; init; }
    public string? CountryName { get; init; }
}

public class CoachDetailsDto : CoachListItemDto
{
    public string? FideId { get; init; }
    public int YearsExperience { get; init; }
    public required string Biography { get; init; }
    public string? Methodology { get; init; }
    public string? CompetitiveExperience { get; init; }
    public int CompletedSessions { get; init; }
    public int VideoCount { get; init; }
    public int UpcomingGroupSessions { get; init; }
}

public class CoachSearch : BaseSearch
{
    public int? SpecializationId { get; set; }
    public int? FideTitleId { get; set; }
    public int? CountryId { get; set; }
    public double? MinAverageRating { get; set; }
    public string? SortBy { get; set; }
}

public class CoachApplicationRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Choose a FIDE title from the list.")]
    public int? FideTitleId { get; set; }

    [RegularExpression("^[0-9]{4,10}$", ErrorMessage = "FIDE ID must contain 4-10 digits.")]
    public string? FideId { get; set; }

    [Range(1000, 3000, ErrorMessage = "FIDE rating must be between 1000 and 3000.")]
    public int FideRating { get; set; }

    [Range(0, 60, ErrorMessage = "Years of experience must be between 0 and 60.")]
    public int YearsExperience { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Choose a specialization from the list.")]
    public int SpecializationId { get; set; }

    [Required(ErrorMessage = "Biography is required.")]
    [StringLength(2000, MinimumLength = 30, ErrorMessage = "The biography must have between 30 and 2000 characters.")]
    public string Biography { get; set; } = string.Empty;

    [StringLength(1000, ErrorMessage = "The methodology can have at most 1000 characters.")]
    public string? Methodology { get; set; }

    [StringLength(1000, ErrorMessage = "Competitive experience can have at most 1000 characters.")]
    public string? CompetitiveExperience { get; set; }

    [Range(500, 50000, ErrorMessage = "The price per session must be between 5.00 and 500.00 EUR (in cents: 500-50000).")]
    public long SessionPriceCents { get; set; }
}

public class CoachVerificationListItemDto
{
    public int Id { get; init; }
    public required string FullName { get; init; }
    public string? FideTitleCode { get; init; }
    public int FideRating { get; init; }
    public VerificationStatus Status { get; init; }
    public DateTime SubmittedAt { get; init; }
    public int? ProfileImageId { get; init; }
}

public class CoachVerificationDetailsDto
{
    public int Id { get; init; }
    public required string FullName { get; init; }
    public required string Email { get; init; }
    public string? CountryName { get; init; }
    public string? FideTitleName { get; init; }
    public string? FideId { get; init; }
    public int FideRating { get; init; }
    public int YearsExperience { get; init; }
    public required string SpecializationName { get; init; }
    public required string Biography { get; init; }
    public string? Methodology { get; init; }
    public string? CompetitiveExperience { get; init; }
    public VerificationStatus Status { get; init; }
    public DateTime SubmittedAt { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string? ReviewedByName { get; init; }
    public string? RejectionReason { get; init; }
    public int? ProfileImageId { get; init; }
    public IReadOnlyList<CoachDocumentDto> Documents { get; init; } = [];
}

public class CoachDocumentDto
{
    public int Id { get; init; }
    public required string DocumentTypeName { get; init; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public long SizeBytes { get; init; }
    public DateTime UploadedAt { get; init; }
}

public class CoachVerificationSearch : BaseSearch
{
    public VerificationStatus? Status { get; set; }
}

public class CoachAvailabilityDto
{
    public int Id { get; init; }
    public DayOfWeek DayOfWeek { get; init; }
    public TimeOnly StartTime { get; init; }
    public TimeOnly EndTime { get; init; }
}

public class CoachAvailabilityRequest
{
    [EnumDataType(typeof(DayOfWeek), ErrorMessage = "Choose a day of the week.")]
    public DayOfWeek DayOfWeek { get; set; }

    [Required(ErrorMessage = "Start time is required (format HH:mm).")]
    public TimeOnly StartTime { get; set; }

    [Required(ErrorMessage = "End time is required (format HH:mm).")]
    public TimeOnly EndTime { get; set; }
}

public class TimeSlotDto
{
    public DateTime StartsAt { get; init; }
    public DateTime EndsAt { get; init; }
    public bool IsAvailable { get; init; }
}

public class BookingDto
{
    public int Id { get; init; }
    public int CoachProfileId { get; init; }
    public required string CoachName { get; init; }
    public string? CoachTitleCode { get; init; }
    public required string StudentName { get; init; }
    public DateTime StartsAt { get; init; }
    public int DurationMinutes { get; init; }
    public SessionFormat Format { get; init; }
    public string? Focus { get; init; }
    public string? PgnText { get; init; }
    public string? CoachFeedback { get; init; }
    public long PriceCents { get; init; }
    public BookingStatus Status { get; init; }
    public bool IsPaid { get; init; }
    public string? CancellationReason { get; init; }
    public DateTime CreatedAt { get; init; }
    public bool CanCancel { get; init; }
    public bool CanReview { get; init; }
}

public class BookingSearch : BaseSearch
{
    public BookingStatus? Status { get; set; }
    public bool AsCoach { get; set; }
}

public class CreateBookingRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Choose a coach.")]
    public int CoachProfileId { get; set; }

    [Required(ErrorMessage = "Choose a slot.")]
    public DateTime StartsAt { get; set; }

    [Range(60, 120, ErrorMessage = "The duration must be 60, 90 or 120 minutes.")]
    public int DurationMinutes { get; set; } = 60;

    [EnumDataType(typeof(SessionFormat), ErrorMessage = "Choose a format: video call or PGN analysis.")]
    public SessionFormat Format { get; set; }

    [StringLength(500, ErrorMessage = "The session focus can have at most 500 characters.")]
    public string? Focus { get; set; }

    [StringLength(20000, ErrorMessage = "PGN can have at most 20000 characters.")]
    public string? PgnText { get; set; }
}

public class CompleteBookingRequest
{
    [StringLength(4000, ErrorMessage = "Feedback can have at most 4000 characters.")]
    public string? CoachFeedback { get; set; }
}

public class GroupSessionDto
{
    public int Id { get; init; }
    public int CoachProfileId { get; init; }
    public required string CoachName { get; init; }
    public string? CoachTitleCode { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public DifficultyLevel Level { get; init; }
    public DateTime StartsAt { get; init; }
    public int DurationMinutes { get; init; }
    public int Capacity { get; init; }
    public int TakenSeats { get; init; }
    public int RemainingSeats { get; init; }
    public long PricePerSeatCents { get; init; }
    public GroupSessionStatus Status { get; init; }
    public BookingStatus? MyEnrollmentStatus { get; init; }
    public int? MyEnrollmentId { get; init; }
    public bool IsPaid { get; init; }
}

public class GroupSessionSearch : BaseSearch
{
    public int? CoachProfileId { get; set; }
    public DifficultyLevel? Level { get; set; }
    public bool UpcomingOnly { get; set; } = true;
}

public class GroupSessionUpsertRequest
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(120, MinimumLength = 3, ErrorMessage = "The name must have between 3 and 120 characters.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "The description can have at most 2000 characters.")]
    public string? Description { get; set; }

    [EnumDataType(typeof(DifficultyLevel), ErrorMessage = "Choose a difficulty level.")]
    public DifficultyLevel Level { get; set; }

    [Required(ErrorMessage = "The date and time are required.")]
    public DateTime StartsAt { get; set; }

    [Range(30, 240, ErrorMessage = "The duration must be between 30 and 240 minutes.")]
    public int DurationMinutes { get; set; }

    [Range(2, 100, ErrorMessage = "Capacity must be between 2 and 100 seats.")]
    public int Capacity { get; set; }

    [Range(0, 50000, ErrorMessage = "The price per seat must be between 0 and 500.00 EUR (in cents).")]
    public long PricePerSeatCents { get; set; }
}

public class EnrollmentDto
{
    public int Id { get; init; }
    public int GroupSessionId { get; init; }
    public required string SessionTitle { get; init; }
    public required string CoachName { get; init; }
    public DateTime StartsAt { get; init; }
    public BookingStatus Status { get; init; }
    public bool IsPaid { get; init; }
    public long PriceCents { get; init; }
}

public class ReviewDto
{
    public int Id { get; init; }
    public required string AuthorName { get; init; }
    public int? AuthorImageId { get; init; }
    public int Rating { get; init; }
    public required string Comment { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class ReviewSummaryDto
{
    public double AverageRating { get; init; }
    public int TotalCount { get; init; }
    public required ActionAvailability CanReview { get; init; }
    public required PagedResult<ReviewDto> Reviews { get; init; }
}

public class CreateReviewRequest
{
    [Range(1, 5, ErrorMessage = "The rating must be between 1 and 5.")]
    public int Rating { get; set; }

    [Required(ErrorMessage = "A comment is required.")]
    [StringLength(1000, MinimumLength = 10, ErrorMessage = "The comment must have between 10 and 1000 characters.")]
    public string Comment { get; set; } = string.Empty;
}
