using Coachess.Model.Enums;

namespace Coachess.Model.Messaging;

public static class QueueNames
{
    public const string Email = "coachess.email";
    public const string Notification = "coachess.notification";
    public const string GameAnalysis = "coachess.game-analysis";
    public const string RecommenderTraining = "coachess.recommender-training";
    public const string DeadLetterSuffix = ".dlq";
}

public class EmailMessage
{
    public required string To { get; init; }
    public required string Subject { get; init; }
    public required string Body { get; init; }
}

public class NotificationMessage
{
    public int UserId { get; init; }
    public required string Title { get; init; }
    public required string Message { get; init; }
    public string? TitleBs { get; init; }
    public string? MessageBs { get; init; }
    public NotificationType Type { get; init; }
    public bool SendEmail { get; init; }
}

public class GameFinishedMessage
{
    public int GameId { get; init; }
}

public class RecommenderTrainingMessage
{
    public int? RequestedByUserId { get; init; }
    public bool ActivateIfBetter { get; init; } = true;
}
