using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Infrastructure.Messaging.Inbox;

/// <summary>
/// Claims messages with one atomic statement instead of keeping a transaction open while the handler runs
/// (handlers call other services over HTTP). The row is inserted as "in progress"; a second delivery finds it
/// and is skipped, unless the earlier claim has expired. Completing the entry marks the row as processed;
/// abandoning it deletes the row so a retry can claim it again.
/// </summary>
public sealed class EfInboxStore<TContext>(TContext context, TimeProvider timeProvider, IOptions<InboxOptions> options)
    : IInboxStore
    where TContext : DbContext
{
    public async Task<IInboxEntry?> TryBeginAsync(Guid messageId, string type, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var lockedUntil = now + options.Value.ClaimDuration;

        var claimed = await context.Database
            .SqlQuery<Guid>($"""
                INSERT INTO inbox_messages (message_id, type, received_at, processed_at, locked_until)
                VALUES ({messageId}, {type}, {now}, NULL, {lockedUntil})
                ON CONFLICT (message_id) DO UPDATE SET locked_until = EXCLUDED.locked_until
                WHERE inbox_messages.processed_at IS NULL AND inbox_messages.locked_until < {now}
                RETURNING message_id AS "Value"
                """)
            .ToListAsync(cancellationToken);

        return claimed.Count == 0 ? null : new Entry(this, messageId);
    }

    private Task<int> CompleteAsync(Guid messageId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return context.Set<InboxMessage>()
            .Where(m => m.MessageId == messageId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(m => m.ProcessedAt, now).SetProperty(m => m.LockedUntil, (DateTime?)null),
                cancellationToken);
    }

    private Task<int> ReleaseAsync(Guid messageId) =>
        context.Set<InboxMessage>()
            .Where(m => m.MessageId == messageId && m.ProcessedAt == null)
            .ExecuteDeleteAsync(CancellationToken.None);

    private sealed class Entry(EfInboxStore<TContext> store, Guid messageId) : IInboxEntry
    {
        private bool _completed;

        public async Task CompleteAsync(CancellationToken cancellationToken)
        {
            await store.CompleteAsync(messageId, cancellationToken);
            _completed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_completed)
            {
                await store.ReleaseAsync(messageId);
            }
        }
    }
}
