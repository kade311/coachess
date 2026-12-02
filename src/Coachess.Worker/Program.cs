using Coachess.Model.Messaging;
using Coachess.Services.Database;
using Coachess.Services.Infrastructure;
using Coachess.Services.Payments;
using Coachess.Services.Recommender;
using Coachess.Worker.Analysis;
using Coachess.Worker.Handlers;
using Coachess.Worker.Messaging;
using Coachess.Worker.Scheduling;
using Microsoft.EntityFrameworkCore;

DotNetEnv.Env.TraversePath().Load();

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddSimpleConsole(o =>
{
    o.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
    o.UseUtcTimestamp = true;
});

var settings = new CoachessSettings();
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton<SmtpSettings>();
builder.Services.AddSingleton<StockfishSettings>();
builder.Services.AddDbContext<CoachessDbContext>(o => o.UseSqlServer(settings.ConnectionString));
builder.Services.AddHttpClient(StripeGateway.HttpClientName);
builder.Services.AddSingleton<RabbitMqConnectionProvider>();
builder.Services.AddSingleton<IStripeGateway, StripeGateway>();
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddSingleton<IStockfishAnalyzer, StockfishAnalyzer>();
builder.Services.AddScoped<IRecommenderTrainer, RecommenderTrainer>();
builder.Services.AddScoped<IRefundProcessor, RefundProcessor>();
builder.Services.AddScoped<IMessageHandler<EmailMessage>, EmailHandler>();
builder.Services.AddScoped<IMessageHandler<NotificationMessage>, NotificationHandler>();
builder.Services.AddScoped<IMessageHandler<GameFinishedMessage>, GameAnalysisHandler>();
builder.Services.AddScoped<IMessageHandler<RecommenderTrainingMessage>, RecommenderTrainingHandler>();

AddConsumer<EmailMessage>(builder.Services, QueueNames.Email);
AddConsumer<NotificationMessage>(builder.Services, QueueNames.Notification);
AddConsumer<GameFinishedMessage>(builder.Services, QueueNames.GameAnalysis);
AddConsumer<RecommenderTrainingMessage>(builder.Services, QueueNames.RecommenderTraining);
builder.Services.AddHostedService<MaintenanceService>();

await builder.Build().RunAsync();

static void AddConsumer<TMessage>(IServiceCollection services, string queue) =>
    services.AddSingleton<IHostedService>(sp => new QueueConsumer<TMessage>(
        queue,
        sp.GetRequiredService<RabbitMqConnectionProvider>(),
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<ILogger<QueueConsumer<TMessage>>>()));
