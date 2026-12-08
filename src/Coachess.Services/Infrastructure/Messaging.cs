using System.Text;
using System.Text.Json;
using Coachess.Model.Enums;
using Coachess.Model.Localization;
using Coachess.Model.Messaging;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Coachess.Services.Infrastructure;

public sealed class RabbitMqConnectionProvider(CoachessSettings settings, ILogger<RabbitMqConnectionProvider> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _connection;

    public async Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken = default)
    {
        if (_connection is { IsOpen: true })
        {
            return _connection;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_connection is { IsOpen: true })
            {
                return _connection;
            }

            var factory = new ConnectionFactory
            {
                HostName = settings.RabbitHost,
                Port = settings.RabbitPort,
                UserName = settings.RabbitUser,
                Password = settings.RabbitPassword,
                AutomaticRecoveryEnabled = true,
                NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
            };

            var delay = TimeSpan.FromSeconds(1);
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    _connection = await factory.CreateConnectionAsync("coachess", cancellationToken);
                    logger.LogInformation("Connected to RabbitMQ at {Host}:{Port}", settings.RabbitHost, settings.RabbitPort);
                    return _connection;
                }
                catch (Exception ex) when (attempt < 8)
                {
                    logger.LogWarning(ex, "RabbitMQ connection attempt {Attempt} failed, retrying in {Delay}", attempt, delay);
                    await Task.Delay(delay, cancellationToken);
                    delay *= 2;
                }
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public static async Task DeclareQueueAsync(IChannel channel, string queue, CancellationToken cancellationToken)
    {
        var deadLetter = queue + QueueNames.DeadLetterSuffix;
        await channel.QueueDeclareAsync(deadLetter, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = string.Empty,
                ["x-dead-letter-routing-key"] = deadLetter
            }, cancellationToken: cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _lock.Dispose();
    }
}

public interface IMessagePublisher
{
    Task PublishAsync<T>(string queue, T message, CancellationToken cancellationToken = default);
    /// <summary>Sends an in-app notification; texts are English interpolated strings, translated into Bosnian here.</summary>
    Task NotifyAsync(int userId, FormattableString title, FormattableString message, NotificationType type, bool sendEmail = false);
    Task SendEmailAsync(string to, string subject, string body);
}

public sealed class RabbitMqPublisher(RabbitMqConnectionProvider provider, ILogger<RabbitMqPublisher> logger) : IMessagePublisher, IAsyncDisposable
{
    private readonly SemaphoreSlim _channelLock = new(1, 1);
    private readonly HashSet<string> _declaredQueues = [];
    private IChannel? _channel;

    public async Task PublishAsync<T>(string queue, T message, CancellationToken cancellationToken = default)
    {
        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
        await _channelLock.WaitAsync(cancellationToken);
        try
        {
            if (_channel is not { IsOpen: true })
            {
                var connection = await provider.GetConnectionAsync(cancellationToken);
                _channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
                _declaredQueues.Clear();
            }

            if (_declaredQueues.Add(queue))
            {
                await RabbitMqConnectionProvider.DeclareQueueAsync(_channel, queue, cancellationToken);
            }

            var properties = new BasicProperties { Persistent = true, ContentType = "application/json", MessageId = Guid.NewGuid().ToString("N") };
            await _channel.BasicPublishAsync(string.Empty, queue, mandatory: false, basicProperties: properties, body: body, cancellationToken: cancellationToken);
            logger.LogInformation("Published {MessageType} to {Queue}", typeof(T).Name, queue);
        }
        finally
        {
            _channelLock.Release();
        }
    }

    public Task NotifyAsync(int userId, FormattableString title, FormattableString message, NotificationType type, bool sendEmail = false)
    {
        var t = L.Both(title);
        var m = L.Both(message);
        return PublishAsync(QueueNames.Notification, new NotificationMessage
        {
            UserId = userId, Title = t.En, Message = m.En, TitleBs = t.Bs, MessageBs = m.Bs, Type = type, SendEmail = sendEmail
        });
    }

    public Task SendEmailAsync(string to, string subject, string body) =>
        PublishAsync(QueueNames.Email, new EmailMessage { To = to, Subject = subject, Body = body });

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        _channelLock.Dispose();
    }
}
