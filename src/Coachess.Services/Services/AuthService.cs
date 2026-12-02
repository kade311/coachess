using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Model.Exceptions;
using Coachess.Services.Database;
using Coachess.Services.Database.Entities;
using Coachess.Services.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Coachess.Services.Services;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request);
    Task<AuthResponse> LoginAsync(LoginRequest request);
    Task LogoutAsync();
    Task ForgotPasswordAsync(ForgotPasswordRequest request);
    Task ResetPasswordAsync(ResetPasswordRequest request);
    Task ChangePasswordAsync(ChangePasswordRequest request);
}

public sealed class AuthService(
    CoachessDbContext db,
    IPasswordHasher hasher,
    ITokenService tokenService,
    ICurrentUserService currentUser,
    IMessagePublisher publisher,
    IMemoryCache cache,
    CoachessSettings settings,
    ILogger<AuthService> logger) : IAuthService
{
    private const int MaxResetAttempts = 5;

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request)
    {
        var username = request.Username.Trim();
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Username == username))
        {
            throw new ValidationAppException(nameof(request.Username), "Korisničko ime je zauzeto. Odaberite drugo.");
        }

        if (await db.Users.AnyAsync(u => u.Email == email))
        {
            throw new ValidationAppException(nameof(request.Email), "Račun sa ovom e-mail adresom već postoji.");
        }

        if (!await db.Countries.AnyAsync(c => c.Id == request.CountryId))
        {
            throw new ValidationAppException(nameof(request.CountryId), "Odabrana država ne postoji.");
        }

        var playerRoleId = await db.Roles.Where(r => r.Name == Roles.Player).Select(r => r.Id).SingleAsync();
        var user = new User
        {
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Username = username,
            Email = email,
            PhoneNumber = request.PhoneNumber?.Trim(),
            CountryId = request.CountryId,
            PasswordHash = hasher.Hash(request.Password),
            Rating = 1200,
            PuzzleRating = 1200,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UserRoles = [new UserRole { RoleId = playerRoleId }]
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        logger.LogInformation("User {Username} registered", username);

        await publisher.SendEmailAsync(user.Email, "Dobrodošli u Coachess",
            $"Zdravo {user.FirstName},\n\nVaš Coachess račun je uspješno kreiran. Sretno na tabli!\n\nCoachess tim");
        return await BuildResponseAsync(user.Id);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request)
    {
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Username == request.Username.Trim())
            .Select(u => new { u.Id, u.PasswordHash, u.IsActive })
            .FirstOrDefaultAsync();
        if (user is null || !hasher.Verify(request.Password, user.PasswordHash))
        {
            logger.LogWarning("Failed login for {Username}", request.Username);
            throw new UnauthorizedAppException("Pogrešno korisničko ime ili lozinka.");
        }

        if (!user.IsActive)
        {
            throw new ForbiddenException("Vaš račun je deaktiviran. Kontaktirajte administratora.");
        }

        return await BuildResponseAsync(user.Id);
    }

    public async Task LogoutAsync()
    {
        var jti = currentUser.Jti ?? throw new UnauthorizedAppException("Token nije validan.");
        if (!await db.RevokedTokens.AnyAsync(t => t.Jti == jti))
        {
            db.RevokedTokens.Add(new RevokedToken
            {
                Jti = jti,
                UserId = currentUser.UserId,
                ExpiresAt = currentUser.TokenExpiresAt ?? DateTime.UtcNow.AddMinutes(settings.JwtExpiresMinutes),
                RevokedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        cache.Set(TokenRevocationService.CacheKey(jti), true, TimeSpan.FromMinutes(settings.JwtExpiresMinutes));
    }

    public async Task ForgotPasswordAsync(ForgotPasswordRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email && u.IsActive);
        if (user is null)
        {
            logger.LogInformation("Password reset requested for unknown e-mail");
            return;
        }

        var code = SecureCodes.NumericCode(6);
        var existing = await db.PasswordResetTokens.Where(t => t.UserId == user.Id && t.UsedAt == null).ToListAsync();
        foreach (var token in existing)
        {
            token.UsedAt = DateTime.UtcNow;
        }

        db.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = user.Id,
            CodeHash = SecureCodes.Sha256(code),
            ExpiresAt = DateTime.UtcNow.AddMinutes(settings.PasswordResetExpiryMinutes),
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        await publisher.SendEmailAsync(user.Email, "Coachess – kod za reset lozinke",
            $"Zdravo {user.FirstName},\n\nVaš kod za reset lozinke je: {code}\nKod vrijedi {settings.PasswordResetExpiryMinutes} minuta.\n\nAko niste tražili reset, zanemarite ovu poruku.");
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var token = await db.PasswordResetTokens
            .Include(t => t.User)
            .Where(t => t.User.Email == email && t.UsedAt == null && t.ExpiresAt > DateTime.UtcNow)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync();
        if (token is null || token.FailedAttempts >= MaxResetAttempts)
        {
            throw new ValidationAppException(nameof(request.Code), "Kod je istekao ili nije validan. Zatražite novi kod.");
        }

        if (!string.Equals(token.CodeHash, SecureCodes.Sha256(request.Code), StringComparison.Ordinal))
        {
            token.FailedAttempts++;
            await db.SaveChangesAsync();
            throw new ValidationAppException(nameof(request.Code), "Pogrešan kod. Provjerite e-mail i pokušajte ponovo.");
        }

        token.UsedAt = DateTime.UtcNow;
        token.User.PasswordHash = hasher.Hash(request.NewPassword);
        await db.SaveChangesAsync();
        await publisher.NotifyAsync(token.UserId, "Lozinka promijenjena", "Vaša lozinka je uspješno resetovana.", Model.Enums.NotificationType.System);
    }

    public async Task ChangePasswordAsync(ChangePasswordRequest request)
    {
        var user = await db.Users.FirstAsync(u => u.Id == currentUser.UserId);
        if (!hasher.Verify(request.CurrentPassword, user.PasswordHash))
        {
            throw new ValidationAppException(nameof(request.CurrentPassword), "Trenutna lozinka nije ispravna.");
        }

        user.PasswordHash = hasher.Hash(request.NewPassword);
        await db.SaveChangesAsync();
        await publisher.NotifyAsync(user.Id, "Lozinka promijenjena", "Vaša lozinka je uspješno promijenjena.", Model.Enums.NotificationType.System);
    }

    private async Task<AuthResponse> BuildResponseAsync(int userId)
    {
        var dto = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(Projections.UserToDto(DateTime.UtcNow)).SingleAsync();
        var (token, expires) = tokenService.CreateToken(dto.Id, dto.Username, dto.Roles);
        return new AuthResponse { Token = token, ExpiresAt = expires, User = dto };
    }
}

public interface ITokenRevocationService
{
    Task<bool> IsRevokedAsync(string jti);
}

public sealed class TokenRevocationService(CoachessDbContext db, IMemoryCache cache) : ITokenRevocationService
{
    public static string CacheKey(string jti) => "revoked:" + jti;

    public async Task<bool> IsRevokedAsync(string jti)
    {
        if (cache.TryGetValue(CacheKey(jti), out bool revoked))
        {
            return revoked;
        }

        revoked = await db.RevokedTokens.AsNoTracking().AnyAsync(t => t.Jti == jti);
        cache.Set(CacheKey(jti), revoked, TimeSpan.FromMinutes(5));
        return revoked;
    }
}
