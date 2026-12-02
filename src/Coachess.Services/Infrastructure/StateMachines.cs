using Coachess.Model.Enums;
using Coachess.Model.Exceptions;
using Coachess.Services.Database;
using Coachess.Services.Database.Entities;

namespace Coachess.Services.Infrastructure;

public static class BookingStateMachine
{
    private static readonly Dictionary<BookingStatus, BookingStatus[]> Allowed = new()
    {
        [BookingStatus.Pending] = [BookingStatus.Confirmed, BookingStatus.Cancelled],
        [BookingStatus.Confirmed] = [BookingStatus.Completed, BookingStatus.Cancelled],
        [BookingStatus.Cancelled] = [],
        [BookingStatus.Completed] = []
    };

    public static bool CanTransition(BookingStatus from, BookingStatus to) => Allowed[from].Contains(to);

    public static void EnsureTransition(BookingStatus from, BookingStatus to)
    {
        if (!CanTransition(from, to))
        {
            throw new BusinessException($"Promjena statusa iz '{Describe(from)}' u '{Describe(to)}' nije dozvoljena.");
        }
    }

    public static string Describe(BookingStatus status) => status switch
    {
        BookingStatus.Pending => "Na čekanju",
        BookingStatus.Confirmed => "Potvrđeno",
        BookingStatus.Cancelled => "Otkazano",
        BookingStatus.Completed => "Završeno",
        _ => status.ToString()
    };
}

public static class TournamentStateMachine
{
    private static readonly Dictionary<TournamentStatus, TournamentStatus[]> Allowed = new()
    {
        [TournamentStatus.Draft] = [TournamentStatus.Open, TournamentStatus.Cancelled],
        [TournamentStatus.Open] = [TournamentStatus.InProgress, TournamentStatus.Cancelled],
        [TournamentStatus.InProgress] = [TournamentStatus.Completed, TournamentStatus.Cancelled],
        [TournamentStatus.Completed] = [],
        [TournamentStatus.Cancelled] = []
    };

    public static void EnsureTransition(TournamentStatus from, TournamentStatus to)
    {
        if (!Allowed[from].Contains(to))
        {
            throw new BusinessException($"Turnir nije moguće prebaciti iz statusa '{from}' u '{to}'.");
        }
    }

    public static IReadOnlyList<TournamentStatus> NextStates(TournamentStatus from) => Allowed[from];
}

public static class VerificationStateMachine
{
    public static void EnsureCanReview(VerificationStatus current)
    {
        if (current != VerificationStatus.Pending)
        {
            throw new BusinessException("Prijava je već obrađena. Odobreni ili odbijeni zahtjev nije moguće ponovo mijenjati.");
        }
    }
}

public static class AuditTrail
{
    public static void Record(CoachessDbContext db, AuditEntityType type, int entityId, string? from, string to, int? userId, string? reason)
    {
        db.StatusAuditLogs.Add(new StatusAuditLog
        {
            EntityType = type,
            EntityId = entityId,
            FromStatus = from,
            ToStatus = to,
            ChangedByUserId = userId,
            Reason = reason,
            CreatedAt = DateTime.UtcNow
        });
    }
}

public static class PriceCalculator
{
    public static long ForDuration(long pricePerHourCents, int durationMinutes)
    {
        if (durationMinutes <= 0)
        {
            throw new BusinessException("Trajanje mora biti veće od 0 minuta.");
        }

        return (long)Math.Round(pricePerHourCents * (decimal)durationMinutes / 60m, MidpointRounding.AwayFromZero);
    }

    public static (long PlatformFee, long CoachPayout) Split(long amountCents, int commissionPercent, bool hasCoach)
    {
        if (!hasCoach)
        {
            return (amountCents, 0);
        }

        var fee = (long)Math.Round(amountCents * (decimal)commissionPercent / 100m, MidpointRounding.AwayFromZero);
        return (fee, amountCents - fee);
    }
}
