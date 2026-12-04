using System.Reflection;
using BuildingBlocks.Domain;

namespace BuildingBlocks.Tests.Domain;

public class EntityTests
{
    private sealed record SomethingHappened(DateTime OccurredAtUtc) : IDomainEvent;

    private static readonly DateTime FixedTime = new(2026, 12, 4, 8, 0, 0, DateTimeKind.Utc);

    private sealed class Note : TenantEntity
    {
        public void DoSomething() => Raise(new SomethingHappened(FixedTime));
    }

    [Fact]
    public void New_entity_gets_a_non_empty_id()
    {
        var note = new Note();

        Assert.NotEqual(Guid.Empty, note.Id);
    }

    [Fact]
    public void Raise_adds_event_and_Clear_removes_it()
    {
        var note = new Note();

        note.DoSomething();
        Assert.Single(note.DomainEvents);

        note.ClearDomainEvents();
        Assert.Empty(note.DomainEvents);
    }

    [Fact]
    public void AssignTenant_sets_tenant_once()
    {
        var note = new Note();
        var tenantId = Guid.NewGuid();

        note.AssignTenant(tenantId);
        note.AssignTenant(tenantId);

        Assert.Equal(tenantId, note.TenantId);
    }

    [Fact]
    public void AssignTenant_twice_with_different_value_throws()
    {
        var note = new Note();
        note.AssignTenant(Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(() => note.AssignTenant(Guid.NewGuid()));
    }

    [Fact]
    public void AssignTenant_with_empty_id_throws()
    {
        var note = new Note();

        Assert.Throws<ArgumentException>(() => note.AssignTenant(Guid.Empty));
    }

    [Fact]
    public void MarkDeleted_sets_flags()
    {
        var note = new Note();
        var userId = Guid.NewGuid();
        var at = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);

        ((ISoftDeletable)note).MarkDeleted(userId, at);

        Assert.True(note.IsDeleted);
        Assert.Equal(at, note.DeletedAt);
        Assert.Equal(userId, note.DeletedBy);
    }

    [Fact]
    public void Audit_setters_record_who_and_when()
    {
        var note = new Note();
        var creator = Guid.NewGuid();
        var editor = Guid.NewGuid();
        var created = new DateTime(2026, 12, 4, 9, 0, 0, DateTimeKind.Utc);
        var updated = created.AddHours(1);

        IAuditable audited = note;
        audited.SetCreated(creator, created);
        audited.SetUpdated(editor, updated);

        Assert.Equal(created, note.CreatedAt);
        Assert.Equal(creator, note.CreatedBy);
        Assert.Equal(updated, note.UpdatedAt);
        Assert.Equal(editor, note.UpdatedBy);
    }

    [Fact]
    public void Audit_setters_are_not_part_of_the_public_entity_surface()
    {
        string[] infrastructureOnly = ["SetCreated", "SetUpdated", "MarkDeleted"];

        foreach (var name in infrastructureOnly)
        {
            Assert.Null(typeof(AuditableEntity).GetMethod(name, BindingFlags.Public | BindingFlags.Instance));
        }
    }

    [Fact]
    public void DomainException_carries_code()
    {
        var ex = new DomainException("note.invalid", "Note is invalid.");

        Assert.Equal("note.invalid", ex.Code);
        Assert.Equal("Note is invalid.", ex.Message);
    }
}
