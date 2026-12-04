using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Messaging;
using BuildingBlocks.Domain;
using BuildingBlocks.Infrastructure.Messaging;
using BuildingBlocks.Infrastructure.Messaging.Outbox;
using BuildingBlocks.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace BuildingBlocks.Tests.Messaging;

public sealed class MessagingFixture : IAsyncLifetime
{
    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4-management")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public PostgresFixture Postgres { get; } = new();

    public RabbitMqOptions RabbitOptions => new()
    {
        HostName = _rabbit.Hostname,
        Port = _rabbit.GetMappedPublicPort(5672),
        VirtualHost = "/",
        UserName = "test",
        Password = "test",
    };

    public async Task InitializeAsync()
    {
        await Task.WhenAll(Postgres.InitializeAsync(), _rabbit.StartAsync());
    }

    public async Task DisposeAsync()
    {
        await Postgres.DisposeAsync();
        await _rabbit.DisposeAsync();
    }
}

public class OutboxTests(MessagingFixture fixture) : IClassFixture<MessagingFixture>
{
    private const string Exchange = "test.events";

    private static readonly DateTime EventTime = new(2026, 12, 5, 7, 59, 30, DateTimeKind.Utc);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 5, 8, 0, 0, TimeSpan.Zero));

    private sealed class NoteMapper : IIntegrationEventMapper
    {
        public OutboundMessage? Map(IDomainEvent domainEvent, AggregateRoot source) => domainEvent switch
        {
            NotePublished e => new OutboundMessage(Exchange, "note.published", "NotePublished", new { e.NoteId }),
            _ => null,
        };
    }

    private TestDbContext Context(Guid tenantId, string? correlationId = "corr-1")
    {
        var correlation = new CorrelationContext();
        if (correlationId is not null)
        {
            correlation.SetCorrelationId(correlationId);
        }

        return PersistenceTestSupport.CreateContext(
            fixture.Postgres,
            new FakeTenant { TenantId = tenantId },
            new FakeUser(),
            _clock,
            new DomainEventsToOutboxInterceptor(new NoteMapper(), correlation));
    }

    private OutboxDispatcher<TestDbContext> Dispatcher(IMessagePublisher publisher, int batchSize = 50)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => PersistenceTestSupport.CreateContext(fixture.Postgres, new FakeTenant(), new FakeUser(), _clock));
        var provider = services.BuildServiceProvider();

        return new OutboxDispatcher<TestDbContext>(
            provider.GetRequiredService<IServiceScopeFactory>(),
            publisher,
            Options.Create(new OutboxOptions { BatchSize = batchSize, MaxAttempts = 3 }),
            _clock,
            NullLogger<OutboxDispatcher<TestDbContext>>.Instance);
    }

    private async Task ClearOutboxAsync()
    {
        await using var context = Context(Guid.NewGuid());
        await context.Set<OutboxMessage>().ExecuteDeleteAsync();
    }

    private async Task<Note> PublishNoteAsync(Guid tenantId)
    {
        await using var context = Context(tenantId);
        var note = new Note("published note");
        note.Publish(EventTime);
        context.Notes.Add(note);
        await context.SaveChangesAsync();
        return note;
    }

    [Fact]
    public async Task Domain_event_is_written_to_outbox_in_same_save()
    {
        await ClearOutboxAsync();
        var tenant = Guid.NewGuid();

        var note = await PublishNoteAsync(tenant);

        await using var check = Context(tenant);
        var message = await check.Set<OutboxMessage>().SingleAsync();
        Assert.Equal("note.published", message.RoutingKey);
        Assert.Equal(Exchange, message.Exchange);
        Assert.Equal(tenant, message.TenantId);
        Assert.Equal("corr-1", message.CorrelationId);
        Assert.Contains(note.Id.ToString(), message.Payload, StringComparison.Ordinal);
        Assert.Null(message.ProcessedAt);
        Assert.Equal(EventTime, message.OccurredAt);
        Assert.Empty(note.DomainEvents);
    }

    [Fact]
    public async Task Failed_save_writes_no_outbox_row()
    {
        await ClearOutboxAsync();
        var tenant = Guid.NewGuid();

        await using (var context = Context(tenant))
        {
            var note = new Note(new string('x', 500)); // longer than the column allows
            note.Publish(EventTime);
            context.Notes.Add(note);
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }

        await using var check = Context(tenant);
        Assert.Equal(0, await check.Set<OutboxMessage>().CountAsync());
    }

    [Fact]
    public async Task Dispatcher_publishes_with_routing_key_and_headers_then_marks_processed()
    {
        await ClearOutboxAsync();
        var options = fixture.RabbitOptions;
        var factory = new ConnectionFactory
        {
            HostName = options.HostName,
            Port = options.Port,
            UserName = options.UserName,
            Password = options.Password,
        };
        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true);
        var queue = (await channel.QueueDeclareAsync()).QueueName;
        await channel.QueueBindAsync(queue, Exchange, "note.*");

        var tenant = Guid.NewGuid();
        var note = await PublishNoteAsync(tenant);

        await using var connectionProvider = new RabbitMqConnectionProvider(Options.Create(options));
        var dispatcher = Dispatcher(new RabbitMqPublisher(connectionProvider));

        Assert.Equal(1, await dispatcher.DispatchPendingAsync(CancellationToken.None));
        Assert.Equal(0, await dispatcher.DispatchPendingAsync(CancellationToken.None));

        var delivered = await channel.BasicGetAsync(queue, autoAck: true);
        Assert.NotNull(delivered);
        Assert.Equal("note.published", delivered.RoutingKey);
        Assert.Equal("NotePublished", delivered.BasicProperties.Type);
        Assert.Equal("corr-1", Encoding.UTF8.GetString((byte[])delivered.BasicProperties.Headers![MessageHeaders.CorrelationId]!));
        Assert.Equal(tenant.ToString(), Encoding.UTF8.GetString((byte[])delivered.BasicProperties.Headers![MessageHeaders.TenantId]!));

        var envelope = JsonSerializer.Deserialize<MessageEnvelope>(delivered.Body.Span, JsonSerializerOptions.Web)!;
        Assert.Equal(tenant, envelope.TenantId);
        Assert.Equal(note.Id, envelope.Payload.GetProperty("noteId").GetGuid());

        await using var check = Context(tenant);
        Assert.NotNull((await check.Set<OutboxMessage>().SingleAsync()).ProcessedAt);
    }

    [Fact]
    public async Task Publish_failure_increments_attempts_and_keeps_message_pending()
    {
        await ClearOutboxAsync();
        var tenant = Guid.NewGuid();
        await PublishNoteAsync(tenant);
        var publisher = new Mock<IMessagePublisher>();
        publisher
            .Setup(p => p.PublishAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageEnvelope>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("broker down"));

        await Dispatcher(publisher.Object).DispatchPendingAsync(CancellationToken.None);

        await using var check = Context(tenant);
        var message = await check.Set<OutboxMessage>().SingleAsync();
        Assert.Null(message.ProcessedAt);
        Assert.Equal(1, message.Attempts);
        Assert.Contains("broker down", message.LastError, StringComparison.Ordinal);
    }

    private sealed class CountingPublisher : IMessagePublisher
    {
        public ConcurrentDictionary<Guid, int> Published { get; } = new();

        public async Task PublishAsync(string exchange, string routingKey, MessageEnvelope message, CancellationToken cancellationToken)
        {
            await Task.Delay(30, cancellationToken);
            Published.AddOrUpdate(message.MessageId, 1, (_, count) => count + 1);
        }
    }

    [Fact]
    public async Task Two_dispatchers_running_together_publish_each_message_once()
    {
        await ClearOutboxAsync();
        var tenant = Guid.NewGuid();
        for (var i = 0; i < 6; i++)
        {
            await PublishNoteAsync(tenant);
        }

        var publisher = new CountingPublisher();
        var first = Dispatcher(publisher, batchSize: 3);
        var second = Dispatcher(publisher, batchSize: 3);

        var sent = await Task.WhenAll(
            first.DispatchPendingAsync(CancellationToken.None),
            second.DispatchPendingAsync(CancellationToken.None));

        Assert.Equal(6, sent.Sum());
        Assert.Equal(6, publisher.Published.Count);
        Assert.All(publisher.Published.Values, count => Assert.Equal(1, count));
    }

    [Fact]
    public async Task Message_claimed_by_another_dispatcher_is_skipped_until_the_claim_expires()
    {
        await ClearOutboxAsync();
        var tenant = Guid.NewGuid();
        await PublishNoteAsync(tenant);
        var now = _clock.GetUtcNow().UtcDateTime;
        await using (var context = Context(tenant))
        {
            await context.Set<OutboxMessage>().ExecuteUpdateAsync(s => s
                .SetProperty(m => m.LockId, Guid.NewGuid())
                .SetProperty(m => m.LockedUntil, now.AddSeconds(10)));
        }

        var publisher = new CountingPublisher();
        var dispatcher = Dispatcher(publisher);

        Assert.Equal(0, await dispatcher.DispatchPendingAsync(CancellationToken.None));

        _clock.Advance(TimeSpan.FromSeconds(11));
        Assert.Equal(1, await dispatcher.DispatchPendingAsync(CancellationToken.None));
        Assert.Single(publisher.Published);
    }

    [Fact]
    public async Task Message_is_not_retried_after_max_attempts()
    {
        await ClearOutboxAsync();
        var tenant = Guid.NewGuid();
        await PublishNoteAsync(tenant);
        var publisher = new Mock<IMessagePublisher>();
        publisher
            .Setup(p => p.PublishAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageEnvelope>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("broker down"));
        var dispatcher = Dispatcher(publisher.Object);

        for (var i = 0; i < 5; i++)
        {
            await dispatcher.DispatchPendingAsync(CancellationToken.None);
        }

        publisher.Verify(
            p => p.PublishAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageEnvelope>(), It.IsAny<CancellationToken>()),
            Times.Exactly(3));
        await using var check = Context(tenant);
        var message = await check.Set<OutboxMessage>().SingleAsync();
        Assert.Equal(3, message.Attempts);
        Assert.Null(message.LockId);
    }
}
