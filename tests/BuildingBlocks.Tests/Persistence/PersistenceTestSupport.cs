using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Domain;
using BuildingBlocks.Infrastructure.Persistence;
using BuildingBlocks.Infrastructure.Messaging.Inbox;
using BuildingBlocks.Infrastructure.Messaging.Outbox;
using BuildingBlocks.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;

namespace BuildingBlocks.Tests.Persistence;

public sealed class Note : TenantEntity
{
    public Note(string text) => Text = text;

    public string Text { get; set; }

    public void Publish(DateTime occurredAtUtc) => Raise(new NotePublished(Id, occurredAtUtc));
}

public sealed record NotePublished(Guid NoteId, DateTime OccurredAtUtc) : IDomainEvent;

public sealed class TestDbContext(DbContextOptions<TestDbContext> options, ITenantContext tenant)
    : AppDbContext(options, tenant)
{
    public DbSet<Note> Notes => Set<Note>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Note>(b =>
        {
            b.ToTable("notes");
            b.Property(n => n.Text).HasMaxLength(200);
        });
        modelBuilder.ApplyOutbox();
        modelBuilder.ApplyInbox();

        base.OnModelCreating(modelBuilder);
    }
}

public sealed class FakeTenant : ITenantContext
{
    public Guid? TenantId { get; set; }

    public Guid RequiredTenantId => TenantId ?? throw new InvalidOperationException("No tenant.");
}

public sealed class FakeUser : ICurrentUser
{
    public Guid? UserId { get; set; } = Guid.NewGuid();

    public string? Name => "Test User";

    public IReadOnlySet<string> Roles { get; } = new HashSet<string>();

    public bool IsService => false;

    public bool IsInRole(string role) => Roles.Contains(role);
}

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var db = PersistenceTestSupport.CreateContext(this, new FakeTenant(), new FakeUser(), new FakeTimeProvider());
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

public static class PersistenceTestSupport
{
    public static TestDbContext CreateContext(
        PostgresFixture db,
        FakeTenant tenant,
        FakeUser user,
        TimeProvider clock,
        params IInterceptor[] extraInterceptors)
    {
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseNpgsql(db.ConnectionString)
            .AddInterceptors(
                [
                    new TenantGuardInterceptor(tenant),
                    new SoftDeleteInterceptor(user, clock),
                    new AuditingInterceptor(user, clock),
                    .. extraInterceptors,
                ])
            .Options;

        return new TestDbContext(options, tenant);
    }
}
