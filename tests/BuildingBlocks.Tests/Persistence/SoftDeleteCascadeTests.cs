using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Domain;
using BuildingBlocks.Infrastructure.Persistence;
using BuildingBlocks.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;

namespace BuildingBlocks.Tests.Persistence;

public sealed class Folder : TenantEntity
{
    public string Name { get; set; } = "folder";

    public List<Tag> Tags { get; } = [];

    public List<Attachment> Attachments { get; } = [];

    public List<Comment> Comments { get; } = [];
}

public sealed class Tag
{
    public string Value { get; set; } = string.Empty;
}

public sealed class Attachment : Entity
{
    public string FileName { get; set; } = string.Empty;
}

public sealed class Comment : TenantEntity
{
    public string Text { get; set; } = string.Empty;
}

public sealed class FolderDbContext(DbContextOptions<FolderDbContext> options, ITenantContext tenant)
    : AppDbContext(options, tenant)
{
    public DbSet<Folder> Folders => Set<Folder>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Folder>(b =>
        {
            b.ToTable("folders");
            b.OwnsMany(f => f.Tags, t => t.ToTable("folder_tags"));
            b.HasMany(f => f.Attachments).WithOne().HasForeignKey("FolderId").OnDelete(DeleteBehavior.Cascade);
            b.HasMany(f => f.Comments).WithOne().HasForeignKey("FolderId").OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Attachment>().ToTable("attachments");
        modelBuilder.Entity<Comment>().ToTable("comments");

        base.OnModelCreating(modelBuilder);
    }
}

public sealed class FolderDatabaseFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var db = new FolderDbContext(
            new DbContextOptionsBuilder<FolderDbContext>().UseNpgsql(ConnectionString).Options,
            new FakeTenant());
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

public class SoftDeleteCascadeTests(FolderDatabaseFixture db) : IClassFixture<FolderDatabaseFixture>
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly FakeUser _user = new();

    private FolderDbContext Context(bool auditingFirst = false)
    {
        IInterceptor softDelete = new SoftDeleteInterceptor(_user, _clock);
        IInterceptor auditing = new AuditingInterceptor(_user, _clock);
        var options = new DbContextOptionsBuilder<FolderDbContext>()
            .UseNpgsql(db.ConnectionString)
            .AddInterceptors(
                new TenantGuardInterceptor(new FakeTenant { TenantId = _tenant }),
                auditingFirst ? auditing : softDelete,
                auditingFirst ? softDelete : auditing)
            .Options;
        return new FolderDbContext(options, new FakeTenant { TenantId = _tenant });
    }

    private async Task<Guid> CreateFolderAsync()
    {
        await using var context = Context();
        var folder = new Folder();
        folder.Tags.Add(new Tag { Value = "travel" });
        folder.Tags.Add(new Tag { Value = "2026" });
        folder.Attachments.Add(new Attachment { FileName = "receipt.pdf" });
        folder.Comments.Add(new Comment { Text = "looks fine" });
        context.Folders.Add(folder);
        await context.SaveChangesAsync();
        return folder.Id;
    }

    private async Task DeleteFolderAsync(Guid id, bool auditingFirst = false)
    {
        await using var context = Context(auditingFirst);
        var folder = await context.Folders
            .Include(f => f.Attachments)
            .Include(f => f.Comments)
            .SingleAsync(f => f.Id == id);
        context.Folders.Remove(folder);
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task Soft_deleting_a_parent_keeps_owned_collection_rows()
    {
        var id = await CreateFolderAsync();

        await DeleteFolderAsync(id);

        await using var check = Context();
        var folder = await check.Folders.IgnoreQueryFilters([AppDbContext.SoftDeleteFilter]).SingleAsync(f => f.Id == id);
        Assert.True(folder.IsDeleted);
        Assert.Equal(2, folder.Tags.Count);
    }

    [Fact]
    public async Task Soft_deleting_a_parent_keeps_cascaded_children()
    {
        var id = await CreateFolderAsync();

        await DeleteFolderAsync(id);

        await using var check = Context();
        var folder = await check.Folders
            .IgnoreQueryFilters([AppDbContext.SoftDeleteFilter])
            .Include(f => f.Attachments)
            .Include(f => f.Comments)
            .SingleAsync(f => f.Id == id);
        Assert.Single(folder.Attachments);
        var comment = Assert.Single(folder.Comments);
        Assert.True(comment.IsDeleted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Soft_delete_stamps_update_fields_whatever_the_interceptor_order(bool auditingFirst)
    {
        var id = await CreateFolderAsync();
        _clock.Advance(TimeSpan.FromMinutes(10));

        await DeleteFolderAsync(id, auditingFirst);

        await using var check = Context();
        var folder = await check.Folders.IgnoreQueryFilters([AppDbContext.SoftDeleteFilter]).SingleAsync(f => f.Id == id);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, folder.DeletedAt);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, folder.UpdatedAt);
        Assert.Equal(_user.UserId, folder.UpdatedBy);
    }
}
