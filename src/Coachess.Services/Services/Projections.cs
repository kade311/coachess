using System.Linq.Expressions;
using Coachess.Model.Dtos;
using Coachess.Model.Enums;
using Coachess.Services.Database.Entities;

namespace Coachess.Services.Services;

public static class Projections
{
    public static readonly TimeSpan OnlineWindow = TimeSpan.FromMinutes(2);

    public static Expression<Func<User, UserDto>> UserToDto(DateTime now) => u => new UserDto
    {
        Id = u.Id,
        FirstName = u.FirstName,
        LastName = u.LastName,
        Username = u.Username,
        Email = u.Email,
        PhoneNumber = u.PhoneNumber,
        CountryId = u.CountryId,
        CountryName = u.Country != null ? u.Country.Name : null,
        Bio = u.Bio,
        Rating = u.Rating,
        PuzzleRating = u.PuzzleRating,
        ProfileImageId = u.ProfileImageId,
        IsActive = u.IsActive,
        IsPremium = u.Subscriptions.Any(s => s.Status == SubscriptionStatus.Active && s.EndsAt > now),
        PremiumUntil = u.Subscriptions.Where(s => s.Status == SubscriptionStatus.Active && s.EndsAt > now).Max(s => s.EndsAt),
        CoachProfileId = u.CoachProfile != null ? u.CoachProfile.Id : null,
        CreatedAt = u.CreatedAt,
        Roles = u.UserRoles.Select(r => r.Role.Name).ToList()
    };

    public static Expression<Func<User, PublicUserDto>> PublicUser(DateTime onlineSince) => u => new PublicUserDto
    {
        Id = u.Id,
        Username = u.Username,
        FullName = u.FirstName + " " + u.LastName,
        Rating = u.Rating,
        ProfileImageId = u.ProfileImageId,
        CountryName = u.Country != null ? u.Country.Name : null,
        IsOnline = u.LastSeenAt != null && u.LastSeenAt >= onlineSince
    };

    public static Expression<Func<CoachProfile, CoachListItemDto>> CoachListItem => c => new CoachListItemDto
    {
        Id = c.Id,
        UserId = c.UserId,
        FullName = c.User.FirstName + " " + c.User.LastName,
        FideTitleCode = c.FideTitle != null ? c.FideTitle.Code : null,
        FideTitleName = c.FideTitle != null ? c.FideTitle.Name : null,
        FideRating = c.FideRating,
        SpecializationName = c.Specialization.Name,
        AverageRating = c.Reviews.Select(r => (double?)r.Rating).Average() ?? 0,
        ReviewCount = c.Reviews.Count,
        StudentCount = c.Bookings.Where(b => b.Status == BookingStatus.Completed || b.Status == BookingStatus.Confirmed).Select(b => b.StudentUserId)
            .Union(c.GroupSessions.SelectMany(g => g.Enrollments).Where(e => e.Status == BookingStatus.Completed || e.Status == BookingStatus.Confirmed).Select(e => e.UserId))
            .Count(),
        SessionPriceCents = c.SessionPriceCents,
        ProfileImageId = c.User.ProfileImageId,
        CountryName = c.User.Country != null ? c.User.Country.Name : null
    };
}
