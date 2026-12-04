using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace BuildingBlocks.Tests.Persistence;

public class PersistenceTests(PostgresFixture db) : IClassFixture<PostgresFixture>
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    private TestDbContext ContextFor(Guid tenantId, FakeUser? user = null) =>
        PersistenceTestSupport.CreateContext(db, new FakeTenant { TenantId = tenantId }, user ?? new FakeUser(), _clock);

    private async Task<Note> AddNoteAsync(Guid tenantId, string text)
    {
        await using var context = ContextFor(tenantId);
        var note = new Note(text);
        context.Notes.Add(note);
        await context.SaveChangesAsync();
        return note;
    }

    [Fact]
    public async Task Query_returns_only_current_tenant_rows()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        await AddNoteAsync(tenantA, "note of A");
        await AddNoteAsync(tenantB, "note of B");

        await using var context = ContextFor(tenantA);
        var notes = await context.Notes.ToListAsync();

        Assert.Single(notes);
        Assert.Equal("note of A", notes[0].Text);
    }

    [Fact]
    public async Task Query_without_tenant_returns_nothing()
    {
        await AddNoteAsync(Guid.NewGuid(), "some note");

        await using var context = PersistenceTestSupport.CreateContext(db, new FakeTenant(), new FakeUser(), _clock);

        Assert.Empty(await context.Notes.ToListAsync());
    }

    [Fact]
    public async Task Added_entity_gets_current_tenant_id()
    {
        var tenant = Guid.NewGuid();

        var note = await AddNoteAsync(tenant, "auto tenant");

        Assert.Equal(tenant, note.TenantId);
    }

    [Fact]
    public async Task Saving_entity_of_other_tenant_throws()
    {
        await using var context = ContextFor(Guid.NewGuid());
        var note = new Note("foreign");
        note.AssignTenant(Guid.NewGuid());
        context.Notes.Add(note);

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Remove_marks_deleted_instead_of_physical_delete()
    {
        var tenant = Guid.NewGuid();
        var note = await AddNoteAsync(tenant, "to delete");
        var deleter = new FakeUser();

        await using (var context = ContextFor(tenant, deleter))
        {
            var loaded = await context.Notes.SingleAsync(n => n.Id == note.Id);
            context.Notes.Remove(loaded);
            await context.SaveChangesAsync();
        }

        await using var check = ContextFor(tenant);
        Assert.False(await check.Notes.AnyAsync(n => n.Id == note.Id));

        var raw = await check.Notes
            .IgnoreQueryFilters([AppDbContext.SoftDeleteFilter])
            .SingleAsync(n => n.Id == note.Id);
        Assert.True(raw.IsDeleted);
        Assert.Equal(deleter.UserId, raw.DeletedBy);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, raw.DeletedAt);
    }

    [Fact]
    public async Task Audit_fields_are_set_on_create_and_update()
    {
        var tenant = Guid.NewGuid();
        var creator = new FakeUser();
        var editor = new FakeUser();
        Guid noteId;

        await using (var context = ContextFor(tenant, creator))
        {
            var note = new Note("audited");
            context.Notes.Add(note);
            await context.SaveChangesAsync();
            noteId = note.Id;
        }

        _clock.Advance(TimeSpan.FromMinutes(5));
        await using (var context = ContextFor(tenant, editor))
        {
            var note = await context.Notes.SingleAsync(n => n.Id == noteId);
            note.Text = "edited";
            await context.SaveChangesAsync();
        }

        await using var check = ContextFor(tenant);
        var saved = await check.Notes.SingleAsync(n => n.Id == noteId);
        Assert.Equal(creator.UserId, saved.CreatedBy);
        Assert.Equal(new DateTime(2026, 12, 4, 9, 0, 0, DateTimeKind.Utc), saved.CreatedAt);
        Assert.Equal(editor.UserId, saved.UpdatedBy);
        Assert.Equal(new DateTime(2026, 12, 4, 9, 5, 0, DateTimeKind.Utc), saved.UpdatedAt);
    }

    [Fact]
    public async Task Repository_and_unit_of_work_save_and_soft_delete()
    {
        var tenant = Guid.NewGuid();
        Guid noteId;

        await using (var context = ContextFor(tenant))
        {
            var repository = new EfRepository<Note, TestDbContext>(context);
            var unitOfWork = new UnitOfWork<TestDbContext>(context);
            var note = new Note("via repository");
            await repository.AddAsync(note, CancellationToken.None);
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
            noteId = note.Id;

            Assert.True(await repository.ExistsAsync(n => n.Text == "via repository", CancellationToken.None));

            repository.Remove(note);
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
        }

        await using var check = ContextFor(tenant);
        Assert.Null(await new EfRepository<Note, TestDbContext>(check).GetByIdAsync(noteId, CancellationToken.None));
    }
}
