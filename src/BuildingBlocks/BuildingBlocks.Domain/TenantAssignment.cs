namespace BuildingBlocks.Domain;

internal static class TenantAssignment
{
    /// <summary>Returns the tenant to store; an entity cannot be moved to another tenant once it has one.</summary>
    public static Guid Validate(Guid current, Guid requested)
    {
        if (requested == Guid.Empty)
        {
            throw new ArgumentException("Tenant id cannot be empty.", nameof(requested));
        }

        if (current != Guid.Empty && current != requested)
        {
            throw new InvalidOperationException("An entity cannot be moved to another tenant.");
        }

        return requested;
    }
}
