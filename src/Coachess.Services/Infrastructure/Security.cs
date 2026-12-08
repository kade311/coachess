using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Coachess.Model.Common;
using Coachess.Model.Exceptions;
using Coachess.Model.Localization;
using Microsoft.AspNetCore.Http;

namespace Coachess.Services.Infrastructure;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string Prefix = "pbkdf2-sha256";
    private const int Iterations = 100_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"{Prefix}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    public bool Verify(string password, string hash)
    {
        var parts = hash.Split('$');
        if (parts.Length != 4 || parts[0] != Prefix || !int.TryParse(parts[1], out var iterations))
        {
            return false;
        }

        var salt = Convert.FromBase64String(parts[2]);
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}

public static class SecureCodes
{
    private const string Alphanumeric = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string NumericCode(int length)
    {
        var sb = new StringBuilder(length);
        for (var i = 0; i < length; i++)
        {
            sb.Append(RandomNumberGenerator.GetInt32(0, 10));
        }

        return sb.ToString();
    }

    public static string AlphanumericCode(int length)
    {
        var sb = new StringBuilder(length);
        for (var i = 0; i < length; i++)
        {
            sb.Append(Alphanumeric[RandomNumberGenerator.GetInt32(0, Alphanumeric.Length)]);
        }

        return sb.ToString();
    }

    public static string Sha256(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}

public interface ICurrentUserService
{
    int UserId { get; }
    int? TryGetUserId();
    bool IsInRole(string role);
    bool IsAdmin { get; }
    string? Jti { get; }
    DateTime? TokenExpiresAt { get; }
}

public sealed class CurrentUserService(IHttpContextAccessor accessor) : ICurrentUserService
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public int UserId => TryGetUserId() ?? throw new UnauthorizedAppException(L.T($"You are not signed in."));

    public int? TryGetUserId()
    {
        var value = Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, out var id) ? id : null;
    }

    public bool IsInRole(string role) => Principal?.IsInRole(role) ?? false;

    public bool IsAdmin => IsInRole(Roles.Admin);

    public string? Jti => Principal?.FindFirstValue("jti");

    public DateTime? TokenExpiresAt =>
        long.TryParse(Principal?.FindFirstValue("exp"), out var exp) ? DateTimeOffset.FromUnixTimeSeconds(exp).UtcDateTime : null;
}

public interface ITokenService
{
    (string Token, DateTime ExpiresAt) CreateToken(int userId, string username, IEnumerable<string> roles);
}
