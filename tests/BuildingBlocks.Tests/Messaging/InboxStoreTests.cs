using BuildingBlocks.Infrastructure.Messaging.Inbox;
using BuildingBlocks.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace BuildingBlocks.Tests.Messaging;

public class InboxStoreTests(PostgresFixture db) : IClassFixture<PostgresFixture>
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 5, 8, 0, 0, TimeSpan.Zero));

    private static readonly IOptions<InboxOptions> Options =
        Microsoft.Extensions.Options.Options.Create(new InboxOptions { ClaimDuration = TimeSpan.FromMinutes(5), RetentionDays = 7 });

    private TestDbContext Context() => PersistenceTestSupport.CreateContext(db, new FakeTenant(), new FakeUser(), _clock);

    private EfInboxStore<TestDbContext> Store(TestDbContext context) => new(context, _clock, Options);

    [Fact]
    public async Task Completed_message_is_not_claimed_again()
    {
        var id = Guid.NewGuid();
        await using var context = Context();
        var store = Store(context);

        await using (var entry = await store.TryBeginAsync(id, "Test", CancellationToken.None))
        {
            Assert.NotNull(entry);
            await entry.CompleteAsync(CancellationToken.None);
        }

        Assert.Null(await store.TryBeginAsync(id, "Test", CancellationToken.None));
    }

    [Fact]
    public async Task Message_in_progress_is_not_claimed_by_a_second_consumer()
    {
        var id = Guid.NewGuid();
        await using var first = Context();
        await using var second = Context();

        await using var entry = await Store(first).TryBeginAsync(id, "Test", CancellationToken.None);

        Assert.NotNull(entry);
        Assert.Null(await Store(second).TryBeginAsync(id, "Test", CancellationToken.None));
    }

    [Fact]
    public async Task Abandoned_claim_is_released_for_a_retry()
    {
        var id = Guid.NewGuid();
        await using var context = Context();
        var store = Store(context);

        await using (var failed = await store.TryBeginAsync(id, "Test", CancellationToken.None))
        {
            Assert.NotNull(failed);
        }

        await using var retry = await store.TryBeginAsync(id, "Test", CancellationToken.None);
        Assert.NotNull(retry);
    }

    [Fact]
    public async Task Expired_claim_of_a_crashed_consumer_is_taken_over()
    {
        var id = Guid.NewGuid();
        await using var crashed = Context();
        await Store(crashed).TryBeginAsync(id, "Test", CancellationToken.None); // never completed nor disposed

        _clock.Advance(TimeSpan.FromMinutes(6));
        await using var other = Context();
        await using var entry = await Store(other).TryBeginAsync(id, "Test", CancellationToken.None);

        Assert.NotNull(entry);
    }

    [Fact]
    public async Task Cleanup_deletes_only_processed_records_older_than_retention()
    {
        await using var context = Context();
        await context.Set<InboxMessage>().ExecuteDeleteAsync();
        var now = _clock.GetUtcNow().UtcDateTime;
        context.Set<InboxMessage>().AddRange(
            new InboxMessage { MessageId = Guid.NewGuid(), Type = "Old", ReceivedAt = now.AddDays(-10), ProcessedAt = now.AddDays(-8) },
            new InboxMessage { MessageId = Guid.NewGuid(), Type = "Recent", ReceivedAt = now.AddDays(-1), ProcessedAt = now.AddDays(-1) },
            new InboxMessage { MessageId = Guid.NewGuid(), Type = "InProgress", ReceivedAt = now.AddDays(-10), LockedUntil = now.AddDays(-10) });
        await context.SaveChangesAsync();

        var services = new ServiceCollection();
        services.AddScoped(_ => Context());
        await using var provider = services.BuildServiceProvider();
        var cleanup = new InboxCleanupService<TestDbContext>(
            provider.GetRequiredService<IServiceScopeFactory>(), Options, _clock, NullLogger<InboxCleanupService<TestDbContext>>.Instance);

        Assert.Equal(1, await cleanup.DeleteExpiredAsync(CancellationToken.None));

        await using var check = Context();
        Assert.Equal(["InProgress", "Recent"], await check.Set<InboxMessage>().Select(m => m.Type).OrderBy(t => t).ToListAsync());
    }
}
