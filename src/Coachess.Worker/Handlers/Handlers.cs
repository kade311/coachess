using Coachess.Model.Enums;
using Coachess.Model.Localization;
using Coachess.Model.Messaging;
using Coachess.Services.Database.Entities;
using Coachess.Services.Database;
using Coachess.Services.Recommender;
using Coachess.Worker.Analysis;
using Coachess.Worker.Messaging;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace Coachess.Worker.Handlers;

public sealed class SmtpSettings
{
    public SmtpSettings()
    {
        Host = Required("SMTP_HOST");
        Port = int.Parse(Required("SMTP_PORT"));
        Username = Environment.GetEnvironmentVariable("SMTP_USERNAME") ?? string.Empty;
        Password = Environment.GetEnvironmentVariable("SMTP_PASSWORD") ?? string.Empty;
        UseSsl = bool.Parse(Required("SMTP_USE_SSL"));
        SenderEmail = Required("SMTP_SENDER_EMAIL");
        SenderName = Required("SMTP_SENDER_NAME");
    }

    public string Host { get; }
    public int Port { get; }
    public string Username { get; }
    public string Password { get; }
    public bool UseSsl { get; }
    public string SenderEmail { get; }
    public string SenderName { get; }

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException($"Environment variable '{name}' is not configured.");
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken);
}

public sealed class SmtpEmailSender(SmtpSettings settings, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings.SenderName, settings.SenderEmail));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        using var client = new SmtpClient();
        var security = settings.UseSsl ? (settings.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls) : SecureSocketOptions.None;
        await client.ConnectAsync(settings.Host, settings.Port, security, cancellationToken);
        if (!string.IsNullOrEmpty(settings.Username))
        {
            await client.AuthenticateAsync(settings.Username, settings.Password, cancellationToken);
        }

        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
        logger.LogInformation("E-mail '{Subject}' sent to {To}", subject, to);
    }
}

public sealed class EmailHandler(IEmailSender sender) : IMessageHandler<EmailMessage>
{
    public Task HandleAsync(EmailMessage message, CancellationToken cancellationToken) => sender.SendAsync(message.To, message.Subject, message.Body, cancellationToken);
}

public sealed class NotificationHandler(CoachessDbContext db, IEmailSender sender, ILogger<NotificationHandler> logger) : IMessageHandler<NotificationMessage>
{
    public async Task HandleAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == message.UserId).Select(u => new { u.Email, u.FirstName, u.IsActive }).FirstOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            logger.LogWarning("Notification for unknown user {UserId} skipped", message.UserId);
            return;
        }

        db.Notifications.Add(new Notification
        {
            UserId = message.UserId,
            Title = message.Title,
            Message = message.Message,
            TitleBs = message.TitleBs,
            MessageBs = message.MessageBs,
            Type = message.Type,
            IsRead = false,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);

        if (message.SendEmail && user.IsActive)
        {
            // The recipient's language is not known here, so the e-mail carries both versions.
            var body = $"Hello {user.FirstName},\n\n{message.Message}\n\nThe Coachess team";
            if (!string.IsNullOrEmpty(message.MessageBs) && message.MessageBs != message.Message)
            {
                body += $"\n\n---\n\nZdravo {user.FirstName},\n\n{message.MessageBs}\n\nCoachess tim";
            }

            await sender.SendAsync(user.Email, "Coachess – " + message.Title, body, cancellationToken);
        }
    }
}

public sealed class GameAnalysisHandler(CoachessDbContext db, IStockfishAnalyzer analyzer, ILogger<GameAnalysisHandler> logger) : IMessageHandler<GameFinishedMessage>
{
    public async Task HandleAsync(GameFinishedMessage message, CancellationToken cancellationToken)
    {
        var game = await db.Games.Include(g => g.TimeControl).FirstOrDefaultAsync(g => g.Id == message.GameId, cancellationToken);
        if (game is null || game.AnalysisStatus == AnalysisStatus.Completed)
        {
            return;
        }

        var moves = game.MovesUci.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var clocks = game.MoveClocksMs.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse).ToArray();
        GameAnalysisResult result;
        try
        {
            result = await analyzer.AnalyzeAsync(moves, clocks, game.TimeControl.BaseMinutes * 60_000L, cancellationToken);
        }
        catch (InvalidDataException ex)
        {
            logger.LogWarning(ex, "Game {GameId} contains moves the engine rejected", game.Id);
            game.AnalysisStatus = AnalysisStatus.Failed;
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var players = new[] { (UserId: game.WhiteUserId, Side: result.White), (UserId: game.BlackUserId, Side: result.Black) };
        foreach (var (userId, side) in players)
        {
            if (userId is null || await db.GameAnalyses.AnyAsync(a => a.GameId == game.Id && a.UserId == userId, cancellationToken))
            {
                continue;
            }

            db.GameAnalyses.Add(new GameAnalysis
            {
                GameId = game.Id,
                UserId = userId.Value,
                OverallAccuracy = side.Overall,
                OpeningAccuracy = side.Opening,
                MiddlegameAccuracy = side.Middlegame,
                EndgameAccuracy = side.Endgame,
                RookEndgameAccuracy = side.RookEndgame,
                OpeningBlunders = side.OpeningBlunders,
                MiddlegameBlunders = side.MiddlegameBlunders,
                EndgameBlunders = side.EndgameBlunders,
                TimeTroubleBlunders = side.TimeTroubleBlunders,
                MovesAnalyzed = side.MovesAnalyzed,
                CreatedAt = DateTime.UtcNow
            });
            var title = L.Both($"Game analysis is ready");
            var text = L.Both($"Game #{game.Id}: accuracy {side.Overall:0}% – the results are now part of your personalized recommendations.");
            db.Notifications.Add(new Notification
            {
                UserId = userId.Value,
                Title = title.En,
                Message = text.En,
                TitleBs = title.Bs,
                MessageBs = text.Bs,
                Type = NotificationType.Game,
                CreatedAt = DateTime.UtcNow
            });
        }

        game.AnalysisStatus = AnalysisStatus.Completed;
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Game {GameId} analyzed: white {White:0.0}%, black {Black:0.0}%", game.Id, result.White.Overall, result.Black.Overall);
    }
}

public sealed class RecommenderTrainingHandler(IRecommenderTrainer trainer, CoachessDbContext db) : IMessageHandler<RecommenderTrainingMessage>
{
    public async Task HandleAsync(RecommenderTrainingMessage message, CancellationToken cancellationToken)
    {
        var outcome = await trainer.TrainAsync(message.RequestedByUserId, message.ActivateIfBetter, cancellationToken);
        if (message.RequestedByUserId is { } adminId)
        {
            db.Notifications.Add(new Notification
            {
                UserId = adminId,
                Title = outcome.Trained ? "Recommendation model trained" : "Model training was not performed",
                TitleBs = outcome.Trained ? "Model preporuke istreniran" : "Treniranje modela nije izvršeno",
                Message = outcome.Message,
                Type = NotificationType.System,
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
