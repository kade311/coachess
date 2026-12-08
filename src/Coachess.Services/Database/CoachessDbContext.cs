using Coachess.Services.Database.Entities;
using Microsoft.EntityFrameworkCore;

namespace Coachess.Services.Database;

public class CoachessDbContext(DbContextOptions<CoachessDbContext> options) : DbContext(options)
{
    private static readonly Dictionary<Type, Type> CascadeDependents = new()
    {
        [typeof(CourseLesson)] = typeof(Course),
        [typeof(LessonProgress)] = typeof(CourseLesson),
        [typeof(ClubPostComment)] = typeof(ClubPost),
        [typeof(CoachAvailability)] = typeof(CoachProfile),
        [typeof(ClubEventRegistration)] = typeof(ClubEvent),
        [typeof(UserRole)] = typeof(User)
    };

    public DbSet<Country> Countries => Set<Country>();
    public DbSet<FideTitle> FideTitles => Set<FideTitle>();
    public DbSet<Specialization> Specializations => Set<Specialization>();
    public DbSet<PuzzleTheme> PuzzleThemes => Set<PuzzleTheme>();
    public DbSet<ContentCategory> ContentCategories => Set<ContentCategory>();
    public DbSet<TournamentFormat> TournamentFormats => Set<TournamentFormat>();
    public DbSet<DocumentType> DocumentTypes => Set<DocumentType>();
    public DbSet<TimeControl> TimeControls => Set<TimeControl>();
    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<User> Users => Set<User>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<RevokedToken> RevokedTokens => Set<RevokedToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<StatusAuditLog> StatusAuditLogs => Set<StatusAuditLog>();
    public DbSet<CoachProfile> CoachProfiles => Set<CoachProfile>();
    public DbSet<CoachDocument> CoachDocuments => Set<CoachDocument>();
    public DbSet<CoachAvailability> CoachAvailabilities => Set<CoachAvailability>();
    public DbSet<TrainingBooking> TrainingBookings => Set<TrainingBooking>();
    public DbSet<GroupSession> GroupSessions => Set<GroupSession>();
    public DbSet<GroupSessionEnrollment> GroupSessionEnrollments => Set<GroupSessionEnrollment>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<VideoGuide> VideoGuides => Set<VideoGuide>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CourseLesson> CourseLessons => Set<CourseLesson>();
    public DbSet<LessonProgress> LessonProgresses => Set<LessonProgress>();
    public DbSet<Puzzle> Puzzles => Set<Puzzle>();
    public DbSet<PuzzleAttempt> PuzzleAttempts => Set<PuzzleAttempt>();
    public DbSet<Game> Games => Set<Game>();
    public DbSet<GameAnalysis> GameAnalyses => Set<GameAnalysis>();
    public DbSet<MatchmakingTicket> MatchmakingTickets => Set<MatchmakingTicket>();
    public DbSet<RecommenderModel> RecommenderModels => Set<RecommenderModel>();
    public DbSet<RecommendationLog> RecommendationLogs => Set<RecommendationLog>();
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<Challenge> Challenges => Set<Challenge>();
    public DbSet<DirectMessage> DirectMessages => Set<DirectMessage>();
    public DbSet<Club> Clubs => Set<Club>();
    public DbSet<ClubMembership> ClubMemberships => Set<ClubMembership>();
    public DbSet<ClubPost> ClubPosts => Set<ClubPost>();
    public DbSet<ClubPostComment> ClubPostComments => Set<ClubPostComment>();
    public DbSet<ClubEvent> ClubEvents => Set<ClubEvent>();
    public DbSet<ClubEventRegistration> ClubEventRegistrations => Set<ClubEventRegistration>();
    public DbSet<Tournament> Tournaments => Set<Tournament>();
    public DbSet<TournamentRegistration> TournamentRegistrations => Set<TournamentRegistration>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Refund> Refunds => Set<Refund>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        ConfigureReference<Country>(b, true);
        ConfigureReference<FideTitle>(b, true);
        ConfigureReference<Specialization>(b, false);
        ConfigureReference<PuzzleTheme>(b, true);
        ConfigureReference<ContentCategory>(b, false);
        ConfigureReference<TournamentFormat>(b, false);
        ConfigureReference<DocumentType>(b, false);

        b.Entity<TimeControl>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<SubscriptionPlan>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(50).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<Role>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(30).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<UserRole>(e =>
        {
            e.HasKey(x => new { x.UserId, x.RoleId });
            e.HasOne(x => x.User).WithMany(x => x.UserRoles).HasForeignKey(x => x.UserId);
            e.HasOne(x => x.Role).WithMany(x => x.UserRoles).HasForeignKey(x => x.RoleId);
        });

        b.Entity<User>(e =>
        {
            e.Property(x => x.FirstName).HasMaxLength(50).IsRequired();
            e.Property(x => x.LastName).HasMaxLength(50).IsRequired();
            e.Property(x => x.Username).HasMaxLength(30).IsRequired();
            e.Property(x => x.Email).HasMaxLength(100).IsRequired();
            e.Property(x => x.PhoneNumber).HasMaxLength(20);
            e.Property(x => x.PasswordHash).HasMaxLength(200).IsRequired();
            e.Property(x => x.Bio).HasMaxLength(1000);
            e.HasIndex(x => x.Username).IsUnique();
            e.HasIndex(x => x.Email).IsUnique();
            e.HasOne(x => x.Country).WithMany().HasForeignKey(x => x.CountryId);
            e.HasOne(x => x.ProfileImage).WithMany().HasForeignKey(x => x.ProfileImageId);
            e.Ignore(x => x.FullName);
        });

        b.Entity<StoredFile>(e =>
        {
            e.Property(x => x.FileName).HasMaxLength(255).IsRequired();
            e.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
            e.Property(x => x.Data).IsRequired();
            e.HasOne(x => x.OwnerUser).WithMany().HasForeignKey(x => x.OwnerUserId);
        });

        b.Entity<RevokedToken>(e =>
        {
            e.Property(x => x.Jti).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.Jti).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        });

        b.Entity<PasswordResetToken>(e =>
        {
            e.Property(x => x.CodeHash).HasMaxLength(128).IsRequired();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        });

        b.Entity<Notification>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
            e.Property(x => x.Message).HasMaxLength(1000).IsRequired();
            e.Property(x => x.TitleBs).HasMaxLength(150);
            e.Property(x => x.MessageBs).HasMaxLength(1000);
            e.HasIndex(x => new { x.UserId, x.IsRead });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        });

        b.Entity<StatusAuditLog>(e =>
        {
            e.Property(x => x.FromStatus).HasMaxLength(30);
            e.Property(x => x.ToStatus).HasMaxLength(30).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasIndex(x => new { x.EntityType, x.EntityId });
            e.HasOne(x => x.ChangedByUser).WithMany().HasForeignKey(x => x.ChangedByUserId);
        });

        b.Entity<CoachProfile>(e =>
        {
            e.Property(x => x.FideId).HasMaxLength(10);
            e.Property(x => x.Biography).HasMaxLength(2000).IsRequired();
            e.Property(x => x.Methodology).HasMaxLength(1000);
            e.Property(x => x.CompetitiveExperience).HasMaxLength(1000);
            e.Property(x => x.RejectionReason).HasMaxLength(500);
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne(x => x.User).WithOne(x => x.CoachProfile).HasForeignKey<CoachProfile>(x => x.UserId);
            e.HasOne(x => x.FideTitle).WithMany().HasForeignKey(x => x.FideTitleId);
            e.HasOne(x => x.Specialization).WithMany().HasForeignKey(x => x.SpecializationId);
            e.HasOne(x => x.ReviewedByUser).WithMany().HasForeignKey(x => x.ReviewedByUserId);
        });

        b.Entity<CoachDocument>(e =>
        {
            e.HasOne(x => x.CoachProfile).WithMany(x => x.Documents).HasForeignKey(x => x.CoachProfileId);
            e.HasOne(x => x.DocumentType).WithMany().HasForeignKey(x => x.DocumentTypeId);
            e.HasOne(x => x.StoredFile).WithMany().HasForeignKey(x => x.StoredFileId);
        });

        b.Entity<CoachAvailability>(e =>
        {
            e.HasOne(x => x.CoachProfile).WithMany(x => x.Availabilities).HasForeignKey(x => x.CoachProfileId);
        });

        b.Entity<TrainingBooking>(e =>
        {
            e.Property(x => x.Focus).HasMaxLength(500);
            e.Property(x => x.CancellationReason).HasMaxLength(500);
            e.Property(x => x.CoachFeedback).HasMaxLength(4000);
            e.HasIndex(x => new { x.CoachProfileId, x.StartsAt }).IsUnique().HasFilter("[Status] IN (1, 2)");
            e.HasOne(x => x.CoachProfile).WithMany(x => x.Bookings).HasForeignKey(x => x.CoachProfileId);
            e.HasOne(x => x.StudentUser).WithMany().HasForeignKey(x => x.StudentUserId);
            e.HasOne(x => x.CancelledByUser).WithMany().HasForeignKey(x => x.CancelledByUserId);
        });

        b.Entity<GroupSession>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(120).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.HasOne(x => x.CoachProfile).WithMany(x => x.GroupSessions).HasForeignKey(x => x.CoachProfileId);
        });

        b.Entity<GroupSessionEnrollment>(e =>
        {
            e.Property(x => x.CancellationReason).HasMaxLength(500);
            e.HasIndex(x => new { x.GroupSessionId, x.UserId }).IsUnique().HasFilter("[Status] IN (1, 2, 4)");
            e.HasOne(x => x.GroupSession).WithMany(x => x.Enrollments).HasForeignKey(x => x.GroupSessionId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
            e.HasOne(x => x.CancelledByUser).WithMany().HasForeignKey(x => x.CancelledByUserId);
        });

        b.Entity<Review>(e =>
        {
            e.Property(x => x.Comment).HasMaxLength(1000).IsRequired();
            e.HasIndex(x => new { x.CoachProfileId, x.AuthorUserId }).IsUnique();
            e.HasOne(x => x.CoachProfile).WithMany(x => x.Reviews).HasForeignKey(x => x.CoachProfileId);
            e.HasOne(x => x.AuthorUser).WithMany().HasForeignKey(x => x.AuthorUserId);
        });

        b.Entity<VideoGuide>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.VideoUrl).HasMaxLength(500).IsRequired();
            e.HasOne(x => x.ContentCategory).WithMany().HasForeignKey(x => x.ContentCategoryId);
            e.HasOne(x => x.CoachProfile).WithMany(x => x.VideoGuides).HasForeignKey(x => x.CoachProfileId);
            e.HasOne(x => x.ThumbnailFile).WithMany().HasForeignKey(x => x.ThumbnailFileId);
            e.HasOne(x => x.PuzzleTheme).WithMany().HasForeignKey(x => x.PuzzleThemeId);
        });

        b.Entity<Course>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.HasOne(x => x.ContentCategory).WithMany().HasForeignKey(x => x.ContentCategoryId);
            e.HasOne(x => x.CoachProfile).WithMany().HasForeignKey(x => x.CoachProfileId);
            e.HasOne(x => x.ImageFile).WithMany().HasForeignKey(x => x.ImageFileId);
            e.HasOne(x => x.PuzzleTheme).WithMany().HasForeignKey(x => x.PuzzleThemeId);
        });

        b.Entity<CourseLesson>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
            e.Property(x => x.Content).HasMaxLength(8000).IsRequired();
            e.Property(x => x.Fen).HasMaxLength(100);
            e.HasIndex(x => new { x.CourseId, x.OrderNo }).IsUnique();
            e.HasOne(x => x.Course).WithMany(x => x.Lessons).HasForeignKey(x => x.CourseId);
        });

        b.Entity<LessonProgress>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CourseLessonId }).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
            e.HasOne(x => x.CourseLesson).WithMany(x => x.Progresses).HasForeignKey(x => x.CourseLessonId);
        });

        b.Entity<Puzzle>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(120).IsRequired();
            e.Property(x => x.Fen).HasMaxLength(100).IsRequired();
            e.Property(x => x.SolutionMoves).HasMaxLength(200).IsRequired();
            e.Property(x => x.Goal).HasMaxLength(200).IsRequired();
            e.HasIndex(x => new { x.IsActive, x.Rating });
            e.HasOne(x => x.PuzzleTheme).WithMany().HasForeignKey(x => x.PuzzleThemeId);
            e.HasOne(x => x.Club).WithMany().HasForeignKey(x => x.ClubId);
            e.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId);
        });

        b.Entity<PuzzleAttempt>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
            e.HasOne(x => x.Puzzle).WithMany(x => x.Attempts).HasForeignKey(x => x.PuzzleId);
            e.HasOne(x => x.RecommendationLog).WithMany().HasForeignKey(x => x.RecommendationLogId);
        });

        b.Entity<Game>(e =>
        {
            e.Property(x => x.MovesUci).HasMaxLength(4000).IsRequired();
            e.Property(x => x.MoveClocksMs).HasMaxLength(6000).IsRequired();
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne(x => x.WhiteUser).WithMany().HasForeignKey(x => x.WhiteUserId);
            e.HasOne(x => x.BlackUser).WithMany().HasForeignKey(x => x.BlackUserId);
            e.HasOne(x => x.TimeControl).WithMany().HasForeignKey(x => x.TimeControlId);
        });

        b.Entity<GameAnalysis>(e =>
        {
            e.HasIndex(x => new { x.GameId, x.UserId }).IsUnique();
            e.HasOne(x => x.Game).WithMany(x => x.Analyses).HasForeignKey(x => x.GameId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        });

        b.Entity<MatchmakingTicket>(e =>
        {
            e.HasIndex(x => new { x.Status, x.TimeControlId });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
            e.HasOne(x => x.TimeControl).WithMany().HasForeignKey(x => x.TimeControlId);
            e.HasOne(x => x.Game).WithMany().HasForeignKey(x => x.GameId);
        });

        b.Entity<RecommenderModel>(e =>
        {
            e.Property(x => x.Algorithm).HasMaxLength(60).IsRequired();
            e.Property(x => x.FeatureImportanceJson).IsRequired();
            e.Property(x => x.FeatureBaselineJson).IsRequired();
            e.Property(x => x.ModelData).IsRequired();
            e.HasIndex(x => x.Version).IsUnique();
            e.HasOne(x => x.TriggeredByUser).WithMany().HasForeignKey(x => x.TriggeredByUserId);
        });

        b.Entity<RecommendationLog>(e =>
        {
            e.Property(x => x.Explanation).HasMaxLength(2000).IsRequired();
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
            e.HasOne(x => x.Puzzle).WithMany().HasForeignKey(x => x.PuzzleId);
            e.HasOne(x => x.RecommenderModel).WithMany().HasForeignKey(x => x.RecommenderModelId);
        });

        b.Entity<Friendship>(e =>
        {
            e.HasIndex(x => new { x.RequesterId, x.AddresseeId }).IsUnique();
            e.HasOne(x => x.Requester).WithMany().HasForeignKey(x => x.RequesterId);
            e.HasOne(x => x.Addressee).WithMany().HasForeignKey(x => x.AddresseeId);
        });

        b.Entity<Challenge>(e =>
        {
            e.HasOne(x => x.Challenger).WithMany().HasForeignKey(x => x.ChallengerId);
            e.HasOne(x => x.Challenged).WithMany().HasForeignKey(x => x.ChallengedId);
            e.HasOne(x => x.TimeControl).WithMany().HasForeignKey(x => x.TimeControlId);
            e.HasOne(x => x.Game).WithMany().HasForeignKey(x => x.GameId);
        });

        b.Entity<DirectMessage>(e =>
        {
            e.Property(x => x.Content).HasMaxLength(1000).IsRequired();
            e.HasIndex(x => new { x.SenderId, x.ReceiverId, x.SentAt });
            e.HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId);
            e.HasOne(x => x.Receiver).WithMany().HasForeignKey(x => x.ReceiverId);
        });

        b.Entity<Club>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.InviteCode).HasMaxLength(8).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.HasIndex(x => x.InviteCode).IsUnique();
            e.HasOne(x => x.Country).WithMany().HasForeignKey(x => x.CountryId);
            e.HasOne(x => x.LogoFile).WithMany().HasForeignKey(x => x.LogoFileId);
            e.HasOne(x => x.OwnerUser).WithMany().HasForeignKey(x => x.OwnerUserId);
        });

        b.Entity<ClubMembership>(e =>
        {
            e.HasIndex(x => new { x.ClubId, x.UserId }).IsUnique();
            e.HasOne(x => x.Club).WithMany(x => x.Memberships).HasForeignKey(x => x.ClubId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        });

        b.Entity<ClubPost>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
            e.Property(x => x.Content).HasMaxLength(4000).IsRequired();
            e.HasOne(x => x.Club).WithMany(x => x.Posts).HasForeignKey(x => x.ClubId);
            e.HasOne(x => x.AuthorUser).WithMany().HasForeignKey(x => x.AuthorUserId);
            e.HasOne(x => x.ImageFile).WithMany().HasForeignKey(x => x.ImageFileId);
        });

        b.Entity<ClubPostComment>(e =>
        {
            e.Property(x => x.Content).HasMaxLength(1000).IsRequired();
            e.HasOne(x => x.ClubPost).WithMany(x => x.Comments).HasForeignKey(x => x.ClubPostId);
            e.HasOne(x => x.AuthorUser).WithMany().HasForeignKey(x => x.AuthorUserId);
        });

        b.Entity<ClubEvent>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Location).HasMaxLength(200);
            e.HasOne(x => x.Club).WithMany(x => x.Events).HasForeignKey(x => x.ClubId);
            e.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId);
        });

        b.Entity<ClubEventRegistration>(e =>
        {
            e.HasIndex(x => new { x.ClubEventId, x.UserId }).IsUnique();
            e.HasOne(x => x.ClubEvent).WithMany(x => x.Registrations).HasForeignKey(x => x.ClubEventId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        });

        b.Entity<Tournament>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.HasOne(x => x.TournamentFormat).WithMany().HasForeignKey(x => x.TournamentFormatId);
            e.HasOne(x => x.TimeControl).WithMany().HasForeignKey(x => x.TimeControlId);
            e.HasOne(x => x.ImageFile).WithMany().HasForeignKey(x => x.ImageFileId);
            e.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId);
        });

        b.Entity<TournamentRegistration>(e =>
        {
            e.Property(x => x.CancellationReason).HasMaxLength(500);
            e.HasIndex(x => new { x.TournamentId, x.UserId }).IsUnique().HasFilter("[Status] IN (1, 2, 4)");
            e.HasOne(x => x.Tournament).WithMany(x => x.Registrations).HasForeignKey(x => x.TournamentId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
            e.HasOne(x => x.CancelledByUser).WithMany().HasForeignKey(x => x.CancelledByUserId);
        });

        b.Entity<Subscription>(e =>
        {
            e.HasOne(x => x.User).WithMany(x => x.Subscriptions).HasForeignKey(x => x.UserId);
            e.HasOne(x => x.SubscriptionPlan).WithMany().HasForeignKey(x => x.SubscriptionPlanId);
        });

        b.Entity<Payment>(e =>
        {
            e.Property(x => x.Description).HasMaxLength(300).IsRequired();
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.Property(x => x.StripePaymentIntentId).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.StripePaymentIntentId).IsUnique();
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
            e.HasOne(x => x.TrainingBooking).WithMany(x => x.Payments).HasForeignKey(x => x.TrainingBookingId);
            e.HasOne(x => x.GroupSessionEnrollment).WithMany(x => x.Payments).HasForeignKey(x => x.GroupSessionEnrollmentId);
            e.HasOne(x => x.TournamentRegistration).WithMany(x => x.Payments).HasForeignKey(x => x.TournamentRegistrationId);
            e.HasOne(x => x.Subscription).WithMany(x => x.Payments).HasForeignKey(x => x.SubscriptionId);
            e.HasOne(x => x.CoachProfile).WithMany().HasForeignKey(x => x.CoachProfileId);
        });

        b.Entity<Refund>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            e.Property(x => x.StripeRefundId).HasMaxLength(100);
            e.HasIndex(x => x.StripeRefundId).IsUnique().HasFilter("[StripeRefundId] IS NOT NULL");
            e.HasOne(x => x.Payment).WithMany(x => x.Refunds).HasForeignKey(x => x.PaymentId);
            e.HasOne(x => x.ProcessedByUser).WithMany().HasForeignKey(x => x.ProcessedByUserId);
        });

        foreach (var fk in b.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()))
        {
            var dependent = fk.DeclaringEntityType.ClrType;
            var principal = fk.PrincipalEntityType.ClrType;
            var cascade = CascadeDependents.TryGetValue(dependent, out var owner) && owner == principal;
            fk.DeleteBehavior = cascade ? DeleteBehavior.Cascade : fk.IsRequired ? DeleteBehavior.Restrict : DeleteBehavior.NoAction;
        }
    }

    private static void ConfigureReference<T>(ModelBuilder b, bool uniqueCode) where T : class, IReferenceEntity
    {
        b.Entity<T>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => x.Name).IsUnique();
            if (uniqueCode)
            {
                e.HasIndex(x => x.Code).IsUnique().HasFilter("[Code] IS NOT NULL");
            }
        });
    }
}
