using System.ComponentModel.DataAnnotations;
using Coachess.Model.Common;
using Coachess.Model.Enums;

namespace Coachess.Model.Dtos;

public class TournamentDto
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public int TournamentFormatId { get; init; }
    public required string FormatName { get; init; }
    public int TimeControlId { get; init; }
    public required string TimeControlName { get; init; }
    public int Rounds { get; init; }
    public int MaxPlayers { get; init; }
    public int RegisteredPlayers { get; init; }
    public int FreeSpots { get; init; }
    public long EntryFeeCents { get; init; }
    public long PrizeFundCents { get; init; }
    public long EstimatedRevenueCents { get; init; }
    public DateTime StartsAt { get; init; }
    public DateTime RegistrationDeadline { get; init; }
    public TournamentStatus Status { get; init; }
    public bool IsPremiumFreeEntry { get; init; }
    public int? ImageFileId { get; init; }
    public BookingStatus? MyRegistrationStatus { get; init; }
    public int? MyRegistrationId { get; init; }
    public bool IsPaid { get; init; }
    public required ActionAvailability CanRegister { get; init; }
}

public class TournamentSearch : BaseSearch
{
    public TournamentStatus? Status { get; set; }
    public bool MineOnly { get; set; }
    public bool CompletedOnly { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

public class TournamentUpsertRequest
{
    [Required(ErrorMessage = "Naziv turnira je obavezan.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "Naziv mora imati između 3 i 150 znakova.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "Opis može imati najviše 2000 znakova.")]
    public string? Description { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Odaberite format turnira.")]
    public int TournamentFormatId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Odaberite vremensku kontrolu.")]
    public int TimeControlId { get; set; }

    [Range(1, 15, ErrorMessage = "Broj rundi mora biti između 1 i 15.")]
    public int Rounds { get; set; }

    [Range(2, 512, ErrorMessage = "Maksimalan broj igrača mora biti između 2 i 512.")]
    public int MaxPlayers { get; set; }

    [Range(0, 100000, ErrorMessage = "Kotizacija mora biti između 0 i 1000,00 EUR (u centima).")]
    public long EntryFeeCents { get; set; }

    [Range(0, 10000000, ErrorMessage = "Nagradni fond mora biti između 0 i 100000,00 EUR (u centima).")]
    public long PrizeFundCents { get; set; }

    [Required(ErrorMessage = "Datum početka je obavezan.")]
    public DateTime StartsAt { get; set; }

    [Required(ErrorMessage = "Rok za registraciju je obavezan.")]
    public DateTime RegistrationDeadline { get; set; }

    public bool IsPremiumFreeEntry { get; set; }

    public int? ImageFileId { get; set; }
}

public class ChangeTournamentStatusRequest
{
    [EnumDataType(typeof(TournamentStatus), ErrorMessage = "Nepoznat status turnira.")]
    public TournamentStatus Status { get; set; }

    [StringLength(500, ErrorMessage = "Razlog može imati najviše 500 znakova.")]
    public string? Reason { get; set; }
}

public class TournamentRegistrationDto
{
    public int Id { get; init; }
    public required PublicUserDto Player { get; init; }
    public BookingStatus Status { get; init; }
    public bool IsPaid { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class TournamentReportDto
{
    public DateTime From { get; init; }
    public DateTime To { get; init; }
    public DateTime GeneratedAt { get; init; }
    public int TournamentCount { get; init; }
    public int TotalPlayers { get; init; }
    public long TotalRevenueCents { get; init; }
    public long TotalPrizeFundCents { get; init; }
    public IReadOnlyList<TournamentReportRowDto> Rows { get; init; } = [];
}

public class TournamentReportRowDto
{
    public required string Name { get; init; }
    public required string FormatName { get; init; }
    public required string TimeControlName { get; init; }
    public DateTime StartsAt { get; init; }
    public TournamentStatus Status { get; init; }
    public int ConfirmedPlayers { get; init; }
    public int MaxPlayers { get; init; }
    public long EntryFeeCents { get; init; }
    public long RevenueCents { get; init; }
    public long PrizeFundCents { get; init; }
}

public class PaymentConfigDto
{
    public required string PublishableKey { get; init; }
    public required string Currency { get; init; }
}

public class CreatePaymentRequest
{
    [EnumDataType(typeof(PaymentPurpose), ErrorMessage = "Nepoznata svrha plaćanja.")]
    public PaymentPurpose Purpose { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Stavka za plaćanje nije odabrana.")]
    public int ReferenceId { get; set; }
}

public class PaymentIntentDto
{
    public int PaymentId { get; init; }
    public required string ClientSecret { get; init; }
    public long AmountCents { get; init; }
    public required string Currency { get; init; }
    public required string Description { get; init; }
}

public class PaymentDto
{
    public int Id { get; init; }
    public required string StripePaymentIntentId { get; init; }
    public int UserId { get; init; }
    public required string UserName { get; init; }
    public PaymentPurpose Purpose { get; init; }
    public required string Description { get; init; }
    public long AmountCents { get; init; }
    public long AmountChargedCents { get; init; }
    public long RefundedAmountCents { get; init; }
    public long PlatformFeeCents { get; init; }
    public long CoachPayoutCents { get; init; }
    public string? CoachName { get; init; }
    public PayoutStatus PayoutStatus { get; init; }
    public required string Currency { get; init; }
    public PaymentStatus Status { get; init; }
    public bool IsPaid { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? PaidAt { get; init; }
    public required ActionAvailability CanRefund { get; init; }
}

public class PaymentDetailsDto : PaymentDto
{
    public IReadOnlyList<RefundDto> Refunds { get; init; } = [];
}

public class RefundDto
{
    public int Id { get; init; }
    public long AmountCents { get; init; }
    public required string Reason { get; init; }
    public RefundStatus Status { get; init; }
    public string? ProcessedByName { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class PaymentSearch : BaseSearch
{
    public PaymentPurpose? Purpose { get; set; }
    public PaymentStatus? Status { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public int? UserId { get; set; }
}

public class RefundRequest
{
    [Range(1, 10000000, ErrorMessage = "Iznos refundacije mora biti veći od 0 (u centima).")]
    public long? AmountCents { get; set; }

    [Required(ErrorMessage = "Razlog refundacije je obavezan.")]
    [StringLength(500, MinimumLength = 5, ErrorMessage = "Razlog mora imati između 5 i 500 znakova.")]
    public string Reason { get; set; } = string.Empty;
}

public class FinanceSummaryDto
{
    public long GrossLast30DaysCents { get; init; }
    public long PendingPayoutsCents { get; init; }
    public long NetCommissionLast30DaysCents { get; init; }
    public long RefundedLast30DaysCents { get; init; }
    public int TransactionsLast30Days { get; init; }
}

public class FinanceReportDto
{
    public DateTime From { get; init; }
    public DateTime To { get; init; }
    public DateTime GeneratedAt { get; init; }
    public long GrossCents { get; init; }
    public long RefundedCents { get; init; }
    public long PlatformFeeCents { get; init; }
    public long CoachPayoutCents { get; init; }
    public IReadOnlyList<FinanceByPurposeDto> ByPurpose { get; init; } = [];
    public IReadOnlyList<FinanceByCoachDto> ByCoach { get; init; } = [];
}

public class FinanceByPurposeDto
{
    public PaymentPurpose Purpose { get; init; }
    public int Count { get; init; }
    public long GrossCents { get; init; }
    public long RefundedCents { get; init; }
    public long PlatformFeeCents { get; init; }
}

public class FinanceByCoachDto
{
    public required string CoachName { get; init; }
    public int Sessions { get; init; }
    public long PayoutCents { get; init; }
    public long PendingPayoutCents { get; init; }
}

public class SubscriptionDto
{
    public int Id { get; init; }
    public required string PlanName { get; init; }
    public SubscriptionInterval Interval { get; init; }
    public long PriceCents { get; init; }
    public SubscriptionStatus Status { get; init; }
    public DateTime? StartsAt { get; init; }
    public DateTime? EndsAt { get; init; }
    public bool IsPaid { get; init; }
}

public class CreateSubscriptionRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Odaberite plan pretplate.")]
    public int SubscriptionPlanId { get; set; }
}

public class DashboardDto
{
    public int ActiveUsers { get; init; }
    public int VerifiedCoaches { get; init; }
    public long MonthlyRevenueCents { get; init; }
    public int ActiveTournaments { get; init; }
    public int PendingVerifications { get; init; }
    public IReadOnlyList<ActivityPointDto> Activity { get; init; } = [];
    public IReadOnlyList<CoachVerificationListItemDto> PendingCoaches { get; init; } = [];
    public IReadOnlyList<PaymentDto> LatestTransactions { get; init; } = [];
}

public class ActivityPointDto
{
    public required string Period { get; init; }
    public int NewUsers { get; init; }
    public int PuzzleAttempts { get; init; }
    public int GamesPlayed { get; init; }
    public long RevenueCents { get; init; }
}

public class ContentStatsDto
{
    public int ActivePuzzles { get; init; }
    public int TotalAttempts30Days { get; init; }
    public double AverageSuccessRate { get; init; }
    public int ActiveVideos { get; init; }
    public int ActiveCourses { get; init; }
    public int LessonCompletions30Days { get; init; }
    public IReadOnlyList<ThemeAccuracyDto> ThemeStats { get; init; } = [];
}

public class FileUploadResultDto
{
    public int Id { get; init; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public long SizeBytes { get; init; }
}
