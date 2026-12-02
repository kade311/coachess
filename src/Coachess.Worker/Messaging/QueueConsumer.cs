using System.Text;
using System.Text.Json;
using Coachess.Services.Infrastructure;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Coachess.Worker.Messaging;

public interface IMessageHandler<in TMessage>
{
    Task HandleAsync(TMessage message, CancellationToken cancellationToken);
}

public sealed class QueueConsumer<TMessage>(
    string queue,
    RabbitMqConnectionProvider connectionProvider,
    IServiceScopeFactory scopeFactory,
    ILogger<QueueConsumer<TMessage>> logger) : BackgroundService
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connection = await connectionProvider.GetConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await RabbitMqConnectionProvider.DeclareQueueAsync(channel, queue, stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, args) =>
        {
            var body = Encoding.UTF8.GetString(args.Body.Span);
            TMessage? message;
            try
            {
                message = JsonSerializer.Deserialize<TMessage>(body);
            }
            catch (JsonException ex)
            {
                logger.LogError(ex, "Invalid message on {Queue}: {Body}", queue, body);
                await channel.BasicNackAsync(args.DeliveryTag, false, false, stoppingToken);
                return;
            }

            if (message is null)
            {
                logger.LogError("Empty message on {Queue}", queue);
                await channel.BasicNackAsync(args.DeliveryTag, false, false, stoppingToken);
                return;
            }

            var processed = await ProcessWithRetryAsync(message, args.BasicProperties.MessageId, stoppingToken);
            if (processed)
            {
                await channel.BasicAckAsync(args.DeliveryTag, false, stoppingToken);
            }
            else
            {
                logger.LogError("Message {MessageId} on {Queue} moved to dead-letter queue after {Attempts} attempts", args.BasicProperties.MessageId, queue, MaxAttempts);
                await channel.BasicNackAsync(args.DeliveryTag, false, false, stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(queue, autoAck: false, consumer: consumer, cancellationToken: stoppingToken);
        logger.LogInformation("Listening on queue {Queue}", queue);
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Consumer for {Queue} stopping", queue);
        }
    }

    private async Task<bool> ProcessWithRetryAsync(TMessage message, string? messageId, CancellationToken cancellationToken)
    {
        var delay = InitialDelay;
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var handler = scope.ServiceProvider.GetRequiredService<IMessageHandler<TMessage>>();
                await handler.HandleAsync(message, cancellationToken);
                logger.LogInformation("Processed {MessageType} {MessageId} from {Queue}", typeof(TMessage).Name, messageId, queue);
                return true;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Attempt {Attempt}/{Max} for {MessageType} {MessageId} failed, retrying in {Delay}", attempt, MaxAttempts, typeof(TMessage).Name, messageId, delay);
                if (attempt == MaxAttempts)
                {
                    return false;
                }

                await Task.Delay(delay, cancellationToken);
                delay *= 2;
            }
        }

        return false;
    }
}
