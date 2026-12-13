using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Coachess.Model.Exceptions;
using Coachess.Model.Localization;
using Coachess.Services.Infrastructure;
using Coachess.Services.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.Tokens;

namespace Coachess.API.Infrastructure;

public sealed class JwtTokenService(CoachessSettings settings) : ITokenService
{
    private readonly SigningCredentials _credentials = new(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.JwtKey)), SecurityAlgorithms.HmacSha256);

    public (string Token, DateTime ExpiresAt) CreateToken(int userId, string username, IEnumerable<string> roles)
    {
        var expires = DateTime.UtcNow.AddMinutes(settings.JwtExpiresMinutes);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, username),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        var token = new JwtSecurityToken(settings.JwtIssuer, settings.JwtAudience, claims, expires: expires, signingCredentials: _credentials);
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger, IHostEnvironment environment)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (AppException ex)
        {
            if (ex.StatusCode >= 500)
            {
                logger.LogError(ex, "{Method} {Path} failed with {Status}", context.Request.Method, context.Request.Path, ex.StatusCode);
            }
            else
            {
                logger.LogWarning("{Method} {Path} -> {Status}: {Message}", context.Request.Method, context.Request.Path, ex.StatusCode, ex.Message);
            }

            var errors = ex is ValidationAppException validation ? validation.Errors : null;
            await WriteAsync(context, ex.StatusCode, ex.Message, errors);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("{Method} {Path} cancelled by client", context.Request.Method, context.Request.Path);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception for {Method} {Path} (user {User}, trace {TraceId})",
                context.Request.Method, context.Request.Path, context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous", context.TraceIdentifier);
            var message = environment.IsDevelopment() ? ex.ToString() : L.T($"Something went wrong on the server. Please try again. (Reference: {context.TraceIdentifier})");
            await WriteAsync(context, StatusCodes.Status500InternalServerError, message, null);
        }
    }

    private static async Task WriteAsync(HttpContext context, int status, string title, IDictionary<string, string[]>? errors)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new ErrorResponse { Title = title, Status = status, Errors = errors });
    }
}

public sealed class ErrorResponse
{
    public required string Title { get; init; }
    public int Status { get; init; }
    public IDictionary<string, string[]>? Errors { get; init; }
}

public sealed class LastSeenMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IUserService users)
    {
        if (int.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            await users.TouchLastSeenAsync(userId);
        }

        await next(context);
    }
}

[Authorize]
public sealed class GameHub(IGameService games, ILogger<GameHub> logger) : Hub
{
    public static string GameGroup(int gameId) => "game-" + gameId;

    public static string UserGroup(int userId) => "user-" + userId;

    public override async Task OnConnectedAsync()
    {
        if (int.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        }

        await base.OnConnectedAsync();
    }

    public async Task JoinGame(int gameId)
    {
        var userId = int.Parse(Context.User!.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (!await games.IsParticipantAsync(gameId, userId))
        {
            logger.LogWarning("User {UserId} tried to join game {GameId} without being a participant", userId, gameId);
            throw new HubException(L.T($"You are not a player in this game."));
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GameGroup(gameId));
    }

    public Task LeaveGame(int gameId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, GameGroup(gameId));
}

public sealed class SignalRGameNotifier(IHubContext<GameHub> hub) : IGameRealtimeNotifier
{
    public Task GameUpdatedAsync(int gameId) => hub.Clients.Group(GameHub.GameGroup(gameId)).SendAsync("GameUpdated", gameId);

    public Task MatchFoundAsync(int userId, int gameId) => hub.Clients.Group(GameHub.UserGroup(userId)).SendAsync("MatchFound", gameId);
}

public sealed partial class KebabCaseTransformer : IOutboundParameterTransformer
{
    public string? TransformOutbound(object? value) => value is null ? null : KebabRegex().Replace(value.ToString()!, "$1-$2").ToLowerInvariant();

    [System.Text.RegularExpressions.GeneratedRegex("([a-z])([A-Z])")]
    private static partial System.Text.RegularExpressions.Regex KebabRegex();
}

/// <summary>
/// All dates are stored in UTC, but SQL Server returns them without a kind, so they would be sent without the "Z" suffix
/// and the clients would read them as local time.
/// </summary>
public sealed class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetDateTime();

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime());
}
