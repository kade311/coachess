using System.Globalization;

namespace Coachess.Services.Infrastructure;

public sealed class CoachessSettings
{
    public CoachessSettings()
    {
        ConnectionString = string.Create(CultureInfo.InvariantCulture,
            $"Server={Required("DB_HOST")},{Required("DB_PORT")};Database={Required("DB_NAME")};User Id={Required("DB_USER")};Password={Required("DB_PASSWORD")};TrustServerCertificate=True;MultipleActiveResultSets=False");
        JwtKey = Required("JWT_KEY");
        JwtIssuer = Required("JWT_ISSUER");
        JwtAudience = Required("JWT_AUDIENCE");
        JwtExpiresMinutes = Int("JWT_EXPIRES_MINUTES");
        RabbitHost = Required("RABBITMQ_HOST");
        RabbitPort = Int("RABBITMQ_PORT");
        RabbitUser = Required("RABBITMQ_USERNAME");
        RabbitPassword = Required("RABBITMQ_PASSWORD");
        StripeSecretKey = Required("STRIPE_SECRET_KEY");
        StripePublishableKey = Required("STRIPE_PUBLISHABLE_KEY");
        StripeWebhookSecret = Optional("STRIPE_WEBHOOK_SECRET");
        Currency = Required("PAYMENT_CURRENCY").ToLowerInvariant();
        PlatformCommissionPercent = Int("PLATFORM_COMMISSION_PERCENT");
        CorsOrigins = Required("CORS_ALLOWED_ORIGINS").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        PasswordResetExpiryMinutes = Int("PASSWORD_RESET_EXPIRY_MINUTES");
        PendingPaymentTimeoutMinutes = Int("PENDING_PAYMENT_TIMEOUT_MINUTES");
        FreeDailyPuzzleLimit = Int("FREE_DAILY_PUZZLE_LIMIT");
        RecommenderMinAuc = double.Parse(Required("RECOMMENDER_MIN_AUC"), CultureInfo.InvariantCulture);
        RecommenderRetrainHours = Int("RECOMMENDER_RETRAIN_HOURS");
        RecommenderMinTrainingSamples = Int("RECOMMENDER_MIN_TRAINING_SAMPLES");
        SeedDataPath = Optional("SEED_DATA_PATH") ?? Path.Combine(AppContext.BaseDirectory, "SeedData");
    }

    public string ConnectionString { get; }
    public string JwtKey { get; }
    public string JwtIssuer { get; }
    public string JwtAudience { get; }
    public int JwtExpiresMinutes { get; }
    public string RabbitHost { get; }
    public int RabbitPort { get; }
    public string RabbitUser { get; }
    public string RabbitPassword { get; }
    public string StripeSecretKey { get; }
    public string StripePublishableKey { get; }
    public string? StripeWebhookSecret { get; }
    public string Currency { get; }
    public int PlatformCommissionPercent { get; }
    public string[] CorsOrigins { get; }
    public int PasswordResetExpiryMinutes { get; }
    public int PendingPaymentTimeoutMinutes { get; }
    public int FreeDailyPuzzleLimit { get; }
    public double RecommenderMinAuc { get; }
    public int RecommenderRetrainHours { get; }
    public int RecommenderMinTrainingSamples { get; }
    public string SeedDataPath { get; }

    public static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Environment variable '{name}' is not configured. Check the .env file.");

    public static string? Optional(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;

    public static int Int(string name) => int.Parse(Required(name), CultureInfo.InvariantCulture);
}
