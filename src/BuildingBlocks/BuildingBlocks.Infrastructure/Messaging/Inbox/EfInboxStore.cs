using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace BuildingBlocks.Infrastructure.Messaging.Inbox;

/// <summary>
/// Inserts the inbox row inside a transaction that stays open while the handler runs. A second delivery
/// of the same message waits on the primary key and then fails with a unique violation, so it is skipped;
/// if the handler fails the transaction rolls back and the message can be processed again.
/// </summary>
public sealed class EfInboxStore<TContext>(TContext context, TimeProvider timeProvider) : IInboxStore
    where TContext : DbContext
{
    private const string UniqueViolation = "23505";

    public async Task<IInboxEntry?> TryBeginAsync(Guid messageId, string type, CancellationToken cancellationToken)
    {
        var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var entry = context.Set<InboxMessage>().Add(new InboxMessage
        {
            MessageId = messageId,
            Type = type,
            ProcessedAt = timeProvider.GetUtcNow().UtcDateTime,
        });

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return new Entry(transaction);
        }
        catch (DbUpdateException ex) when (ex.InnerException is DbException { SqlState: UniqueViolation })
        {
            entry.State = EntityState.Detached;
            await transaction.DisposeAsync();
            return null;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private sealed class Entry(IDbContextTransaction transaction) : IInboxEntry
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction.CommitAsync(cancellationToken);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
