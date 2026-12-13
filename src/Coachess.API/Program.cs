using System.Text;
using System.Text.Json.Serialization;
using Coachess.API.Infrastructure;
using Coachess.Model.Common;
using Coachess.Model.Localization;
using Coachess.Services.Database.Entities;
using Coachess.Services.Database.Seed;
using Coachess.Services.Database;
using Coachess.Services.Infrastructure;
using Coachess.Services.Payments;
using Coachess.Services.Recommender;
using Coachess.Services.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

DotNetEnv.Env.TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);
var settings = new CoachessSettings();
builder.WebHost.UseUrls($"http://0.0.0.0:{CoachessSettings.Int("API_PORT")}");
builder.Logging.AddSimpleConsole(o =>
{
    o.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
    o.UseUtcTimestamp = true;
});

builder.Services.AddSingleton(settings);
builder.Services.AddDbContext<CoachessDbContext>(o => o.UseSqlServer(settings.ConnectionString));
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient(StripeGateway.HttpClientName);

builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddSingleton<ITokenService, JwtTokenService>();
builder.Services.AddSingleton<RabbitMqConnectionProvider>();
builder.Services.AddSingleton<IMessagePublisher, RabbitMqPublisher>();
builder.Services.AddSingleton<IStripeGateway, StripeGateway>();
builder.Services.AddSingleton<RecommenderModelStore>();
builder.Services.AddSingleton<IGameRealtimeNotifier, SignalRGameNotifier>();

builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<ITokenRevocationService, TokenRevocationService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IFileService, FileService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IReferenceService<Country>, ReferenceService<Country>>();
builder.Services.AddScoped<IReferenceService<FideTitle>, ReferenceService<FideTitle>>();
builder.Services.AddScoped<IReferenceService<Specialization>, ReferenceService<Specialization>>();
builder.Services.AddScoped<IReferenceService<PuzzleTheme>, ReferenceService<PuzzleTheme>>();
builder.Services.AddScoped<IReferenceService<ContentCategory>, ReferenceService<ContentCategory>>();
builder.Services.AddScoped<IReferenceService<TournamentFormat>, ReferenceService<TournamentFormat>>();
builder.Services.AddScoped<IReferenceService<DocumentType>, ReferenceService<DocumentType>>();
builder.Services.AddScoped<ITimeControlService, TimeControlService>();
builder.Services.AddScoped<ISubscriptionPlanService, SubscriptionPlanService>();
builder.Services.AddScoped<ICoachService, CoachService>();
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<IGroupSessionService, GroupSessionService>();
builder.Services.AddScoped<IReviewService, ReviewService>();
builder.Services.AddScoped<IVideoGuideService, VideoGuideService>();
builder.Services.AddScoped<ICourseService, CourseService>();
builder.Services.AddScoped<IPuzzleService, PuzzleService>();
builder.Services.AddScoped<IRecommendationService, RecommendationService>();
builder.Services.AddScoped<IRecommenderAdminService, RecommenderAdminService>();
builder.Services.AddScoped<IGameService, GameService>();
builder.Services.AddScoped<IMatchmakingService, MatchmakingService>();
builder.Services.AddScoped<IFriendService, FriendService>();
builder.Services.AddScoped<IChallengeService, ChallengeService>();
builder.Services.AddScoped<IMessageService, MessageService>();
builder.Services.AddScoped<IClubService, ClubService>();
builder.Services.AddScoped<ITournamentService, TournamentService>();
builder.Services.AddScoped<ISubscriptionService, SubscriptionService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IRefundProcessor, RefundProcessor>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<DataSeeder>();

builder.Services
    .AddControllers(o => o.Conventions.Add(new RouteTokenTransformerConvention(new KebabCaseTransformer())))
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.JsonSerializerOptions.Converters.Add(new UtcDateTimeConverter());
    });
builder.Services.Configure<ApiBehaviorOptions>(o => o.InvalidModelStateResponseFactory = context =>
{
    var errors = context.ModelState.Where(e => e.Value?.Errors.Count > 0)
        .ToDictionary(e => e.Key, e => e.Value!.Errors.Select(x => string.IsNullOrEmpty(x.ErrorMessage) ? L.T($"Invalid value.") : L.Text(x.ErrorMessage)).ToArray());
    return new BadRequestObjectResult(new ErrorResponse { Title = L.T($"Please check the entered data."), Status = 400, Errors = errors });
});
builder.Services.AddSignalR().AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = true;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = settings.JwtIssuer,
        ValidAudience = settings.JwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.JwtKey)),
        ClockSkew = TimeSpan.FromSeconds(30)
    };
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var token = context.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
            {
                context.Token = token;
            }

            return Task.CompletedTask;
        },
        OnTokenValidated = async context =>
        {
            var jti = context.Principal?.FindFirst("jti")?.Value ?? context.Principal?.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Jti)?.Value;
            var revocation = context.HttpContext.RequestServices.GetRequiredService<ITokenRevocationService>();
            if (jti is null || await revocation.IsRevokedAsync(jti))
            {
                context.Fail("The token has been revoked.");
            }
        }
    };
});
builder.Services.AddAuthorization();

builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(settings.CorsOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Coachess API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Enter the JWT token returned by /api/auth/login"
    });
    c.AddSecurityRequirement(document => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] });
});

var app = builder.Build();

await DatabaseInitializer.InitializeAsync(app.Services, app.Logger);

// English is the default; the apps send "Accept-Language: bs" when Bosnian is selected.
app.UseRequestLocalization(new RequestLocalizationOptions()
    .SetDefaultCulture("en-US")
    .AddSupportedCultures("en-US", "bs-Latn-BA")
    .AddSupportedUICultures("en", "en-US", "bs", "bs-Latn-BA"));
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseSwagger();
app.UseSwaggerUI();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<LastSeenMiddleware>();
app.MapControllers();
app.MapHub<GameHub>("/hubs/game");
app.Logger.LogInformation("Coachess API started with roles {Roles}", string.Join(", ", Roles.All));
await app.RunAsync();

internal static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, ILogger logger)
    {
        var delay = TimeSpan.FromSeconds(2);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var scope = services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CoachessDbContext>();
                await db.Database.MigrateAsync();
                await scope.ServiceProvider.GetRequiredService<DataSeeder>().SeedAsync();
                logger.LogInformation("Database migrated and seeded");
                return;
            }
            catch (Exception ex) when (attempt < 10)
            {
                logger.LogWarning(ex, "Database initialization attempt {Attempt} failed, retrying in {Delay}", attempt, delay);
                await Task.Delay(delay);
                delay = TimeSpan.FromSeconds(Math.Min(30, delay.TotalSeconds * 2));
            }
        }
    }
}
