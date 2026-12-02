using Coachess.Model.Enums;

namespace Coachess.Services.Database.Entities;

public class Friendship
{
    public int Id { get; set; }
    public int RequesterId { get; set; }
    public User Requester { get; set; } = null!;
    public int AddresseeId { get; set; }
    public User Addressee { get; set; } = null!;
    public FriendshipStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? RespondedAt { get; set; }
}

public class Challenge
{
    public int Id { get; set; }
    public int ChallengerId { get; set; }
    public User Challenger { get; set; } = null!;
    public int ChallengedId { get; set; }
    public User Challenged { get; set; } = null!;
    public int TimeControlId { get; set; }
    public TimeControl TimeControl { get; set; } = null!;
    public ChallengeStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? RespondedAt { get; set; }
    public int? GameId { get; set; }
    public Game? Game { get; set; }
}

public class DirectMessage
{
    public int Id { get; set; }
    public int SenderId { get; set; }
    public User Sender { get; set; } = null!;
    public int ReceiverId { get; set; }
    public User Receiver { get; set; } = null!;
    public string Content { get; set; } = null!;
    public DateTime SentAt { get; set; }
    public DateTime? ReadAt { get; set; }
}

public class Club
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public int CountryId { get; set; }
    public Country Country { get; set; } = null!;
    public int? LogoFileId { get; set; }
    public StoredFile? LogoFile { get; set; }
    public int OwnerUserId { get; set; }
    public User OwnerUser { get; set; } = null!;
    public string InviteCode { get; set; } = null!;
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public ICollection<ClubMembership> Memberships { get; set; } = [];
    public ICollection<ClubPost> Posts { get; set; } = [];
    public ICollection<ClubEvent> Events { get; set; } = [];
}

public class ClubMembership
{
    public int Id { get; set; }
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public ClubRole Role { get; set; }
    public DateTime JoinedAt { get; set; }
}

public class ClubPost
{
    public int Id { get; set; }
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;
    public int AuthorUserId { get; set; }
    public User AuthorUser { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string Content { get; set; } = null!;
    public int? ImageFileId { get; set; }
    public StoredFile? ImageFile { get; set; }
    public DateTime CreatedAt { get; set; }
    public ICollection<ClubPostComment> Comments { get; set; } = [];
}

public class ClubPostComment
{
    public int Id { get; set; }
    public int ClubPostId { get; set; }
    public ClubPost ClubPost { get; set; } = null!;
    public int AuthorUserId { get; set; }
    public User AuthorUser { get; set; } = null!;
    public string Content { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}

public class ClubEvent
{
    public int Id { get; set; }
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string? Description { get; set; }
    public DateTime StartsAt { get; set; }
    public string? Location { get; set; }
    public int? Capacity { get; set; }
    public int CreatedByUserId { get; set; }
    public User CreatedByUser { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public ICollection<ClubEventRegistration> Registrations { get; set; } = [];
}

public class ClubEventRegistration
{
    public int Id { get; set; }
    public int ClubEventId { get; set; }
    public ClubEvent ClubEvent { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}

public class Tournament
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public int TournamentFormatId { get; set; }
    public TournamentFormat TournamentFormat { get; set; } = null!;
    public int TimeControlId { get; set; }
    public TimeControl TimeControl { get; set; } = null!;
    public int Rounds { get; set; }
    public int MaxPlayers { get; set; }
    public long EntryFeeCents { get; set; }
    public long PrizeFundCents { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime RegistrationDeadline { get; set; }
    public TournamentStatus Status { get; set; }
    public bool IsPremiumFreeEntry { get; set; }
    public int? ImageFileId { get; set; }
    public StoredFile? ImageFile { get; set; }
    public int CreatedByUserId { get; set; }
    public User CreatedByUser { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public ICollection<TournamentRegistration> Registrations { get; set; } = [];
}

public class TournamentRegistration
{
    public int Id { get; set; }
    public int TournamentId { get; set; }
    public Tournament Tournament { get; set; } = null!;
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

public class Subscription
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int SubscriptionPlanId { get; set; }
    public SubscriptionPlan SubscriptionPlan { get; set; } = null!;
    public long PriceCents { get; set; }
    public SubscriptionStatus Status { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public ICollection<Payment> Payments { get; set; } = [];
}

public class Payment
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public PaymentPurpose Purpose { get; set; }
    public int? TrainingBookingId { get; set; }
    public TrainingBooking? TrainingBooking { get; set; }
    public int? GroupSessionEnrollmentId { get; set; }
    public GroupSessionEnrollment? GroupSessionEnrollment { get; set; }
    public int? TournamentRegistrationId { get; set; }
    public TournamentRegistration? TournamentRegistration { get; set; }
    public int? SubscriptionId { get; set; }
    public Subscription? Subscription { get; set; }
    public int? CoachProfileId { get; set; }
    public CoachProfile? CoachProfile { get; set; }
    public string Description { get; set; } = null!;
    public long AmountCents { get; set; }
    public long AmountChargedCents { get; set; }
    public long RefundedAmountCents { get; set; }
    public long PlatformFeeCents { get; set; }
    public long CoachPayoutCents { get; set; }
    public PayoutStatus PayoutStatus { get; set; }
    public string Currency { get; set; } = null!;
    public string StripePaymentIntentId { get; set; } = null!;
    public PaymentStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public ICollection<Refund> Refunds { get; set; } = [];
}

public class Refund
{
    public int Id { get; set; }
    public int PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;
    public long AmountCents { get; set; }
    public string? StripeRefundId { get; set; }
    public string Reason { get; set; } = null!;
    public RefundStatus Status { get; set; }
    public int? ProcessedByUserId { get; set; }
    public User? ProcessedByUser { get; set; }
    public DateTime CreatedAt { get; set; }
}
