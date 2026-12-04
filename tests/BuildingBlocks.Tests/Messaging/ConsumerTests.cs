using System.Collections.Concurrent;
using System.Text.Json;
using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Messaging;
using BuildingBlocks.Infrastructure.Messaging;
using BuildingBlocks.Infrastructure.Messaging.Inbox;
using BuildingBlocks.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using RabbitMQ.Client;

namespace BuildingBlocks.Tests.Messaging;

public class ConsumerTests(MessagingFixture fixture) : IClassFixture<MessagingFixture>
{
    private const string Exchange = "consumer-test.events";

    private sealed class ScopedTenant : ITenantContext, ITenantContextSetter
    {
        public Guid? TenantId { get; private set; }

        public Guid RequiredTenantId => TenantId ?? throw new InvalidOperationException();

        public void SetTenant(Guid tenantId) => TenantId = tenantId;
    }

    public sealed record Seen(Guid MessageId, Guid? Tenant, string? CorrelationId);

    private sealed class RecordingHandler(ITenantContext tenant, ICorrelationContext correlation, HandlerLog log) : IMessageHandler
    {
        public string MessageType => "NotePublished";

        public Task HandleAsync(MessageEnvelope message, CancellationToken cancellationToken)
        {
            log.Seen.Add(new Seen(message.MessageId, tenant.TenantId, correlation.CorrelationId));
            return log.Fail ? throw new InvalidOperationException("handler failed") : Task.CompletedTask;
        }
    }

    public sealed class HandlerLog
    {
        public ConcurrentBag<Seen> Seen { get; } = [];

        public bool Fail { get; init; }
    }

    private static async Task<string> DeclareQueueAsync(IChannel channel, string name)
    {
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true);
        await channel.ExchangeDeclareAsync(name + ".dlx", ExchangeType.Fanout, durable: true);
        await channel.QueueDeclareAsync(name + ".dlq", durable: true, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync(name + ".dlq", name + ".dlx", string.Empty);
        await channel.QueueDeclareAsync(name, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-dead-letter-exchange"] = name + ".dlx" });
        await channel.QueueBindAsync(name, Exchange, "note.*");
        return name;
    }

    private async Task<(RabbitMqConsumer Consumer, ServiceProvider Provider)> StartConsumerAsync(string queue, HandlerLog log)
    {
        var clock = new FakeTimeProvider();
        var services = new ServiceCollection();
        services.AddScoped<ScopedTenant>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<ScopedTenant>());
        services.AddScoped<ITenantContextSetter>(sp => sp.GetRequiredService<ScopedTenant>());
        services.AddSingleton<ICorrelationContext, CorrelationContext>();
        services.AddSingleton(log);
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddScoped(_ => PersistenceTestSupport.CreateContext(fixture.Postgres, new FakeTenant(), new FakeUser(), clock));
        services.Configure<InboxOptions>(_ => { });
        services.AddScoped<IInboxStore, EfInboxStore<TestDbContext>>();
        services.AddScoped<IMessageHandler, RecordingHandler>();
        var provider = services.BuildServiceProvider();

        var consumer = new RabbitMqConsumer(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new RabbitMqConnectionProvider(Options.Create(fixture.RabbitOptions)),
            Options.Create(new RabbitMqConsumerOptions
            {
                QueueName = queue,
                MaxRetryAttempts = 2,
                RetryBaseDelay = TimeSpan.FromMilliseconds(20),
            }),
            TimeProvider.System,
            NullLogger<RabbitMqConsumer>.Instance);
        await consumer.StartAsync(CancellationToken.None);
        return (consumer, provider);
    }

    private static MessageEnvelope Envelope(Guid tenant, string? correlationId = "corr-77") => new(
        Guid.NewGuid(),
        "NotePublished",
        DateTime.UtcNow,
        tenant,
        correlationId,
        JsonSerializer.SerializeToElement(new { noteId = Guid.NewGuid() }));

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the consumer.");
            await Task.Delay(100);
        }
    }

    private async Task<IChannel> OpenChannelAsync()
    {
        var options = fixture.RabbitOptions;
        var connection = await new ConnectionFactory
        {
            HostName = options.HostName,
            Port = options.Port,
            UserName = options.UserName,
            Password = options.Password,
        }.CreateConnectionAsync();
        return await connection.CreateChannelAsync();
    }

    [Fact]
    public async Task Handler_runs_with_message_tenant_and_correlation_id()
    {
        await using var channel = await OpenChannelAsync();
        var queue = await DeclareQueueAsync(channel, "consumer-test.context");
        var log = new HandlerLog();
        var (consumer, provider) = await StartConsumerAsync(queue, log);
        await using var publisher = new RabbitMqPublisher(new RabbitMqConnectionProvider(Options.Create(fixture.RabbitOptions)));
        var tenant = Guid.NewGuid();

        await publisher.PublishAsync(Exchange, "note.published", Envelope(tenant), CancellationToken.None);

        await WaitUntilAsync(() => Task.FromResult(!log.Seen.IsEmpty));
        var seen = Assert.Single(log.Seen);
        Assert.Equal(tenant, seen.Tenant);
        Assert.Equal("corr-77", seen.CorrelationId);

        await consumer.StopAsync(CancellationToken.None);
        await provider.DisposeAsync();
    }

    [Fact]
    public async Task Duplicate_message_is_processed_once()
    {
        await using var channel = await OpenChannelAsync();
        var queue = await DeclareQueueAsync(channel, "consumer-test.duplicate");
        var log = new HandlerLog();
        var (consumer, provider) = await StartConsumerAsync(queue, log);
        await using var publisher = new RabbitMqPublisher(new RabbitMqConnectionProvider(Options.Create(fixture.RabbitOptions)));
        var envelope = Envelope(Guid.NewGuid());

        await publisher.PublishAsync(Exchange, "note.published", envelope, CancellationToken.None);
        await publisher.PublishAsync(Exchange, "note.published", envelope, CancellationToken.None);

        await WaitUntilAsync(async () => (await channel.MessageCountAsync(queue)) == 0 && !log.Seen.IsEmpty);
        await Task.Delay(500);
        Assert.Single(log.Seen);

        await consumer.StopAsync(CancellationToken.None);
        await provider.DisposeAsync();
    }

    [Fact]
    public async Task Failing_handler_ends_in_dead_letter_queue_after_retries()
    {
        await using var channel = await OpenChannelAsync();
        var queue = await DeclareQueueAsync(channel, "consumer-test.failing");
        var log = new HandlerLog { Fail = true };
        var (consumer, provider) = await StartConsumerAsync(queue, log);
        await using var publisher = new RabbitMqPublisher(new RabbitMqConnectionProvider(Options.Create(fixture.RabbitOptions)));

        await publisher.PublishAsync(Exchange, "note.published", Envelope(Guid.NewGuid()), CancellationToken.None);

        await WaitUntilAsync(async () => await channel.MessageCountAsync(queue + ".dlq") == 1);
        Assert.Equal(3, log.Seen.Count); // first attempt + 2 retries

        await consumer.StopAsync(CancellationToken.None);
        await provider.DisposeAsync();
    }

    [Fact]
    public async Task Unreadable_message_goes_straight_to_dead_letter_queue()
    {
        await using var channel = await OpenChannelAsync();
        var queue = await DeclareQueueAsync(channel, "consumer-test.unreadable");
        var log = new HandlerLog();
        var (consumer, provider) = await StartConsumerAsync(queue, log);

        await channel.BasicPublishAsync(Exchange, "note.published", "not json"u8.ToArray());

        await WaitUntilAsync(async () => await channel.MessageCountAsync(queue + ".dlq") == 1);
        Assert.Empty(log.Seen);

        await consumer.StopAsync(CancellationToken.None);
        await provider.DisposeAsync();
    }
}
