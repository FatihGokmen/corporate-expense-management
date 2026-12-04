namespace Identity.Infrastructure.Persistence.Seed;

/// <summary>
/// Fixed ids of the demo data. The Expense service seeds its sample data with the same user ids.
/// </summary>
public static class SeedIds
{
    public static readonly Guid AcmeTenant = new("0193a5b0-0000-7000-8000-000000000001");
    public static readonly Guid GlobexTenant = new("0193a5b0-0000-7000-8000-000000000002");

    public static readonly Guid AcmeAdmin = new("0193a5b0-0001-7000-8000-000000000001");
    public static readonly Guid AcmeHr = new("0193a5b0-0001-7000-8000-000000000002");
    public static readonly Guid AcmeAyse = new("0193a5b0-0001-7000-8000-000000000003");
    public static readonly Guid AcmeMehmet = new("0193a5b0-0001-7000-8000-000000000004");
    public static readonly Guid AcmeManager = new("0193a5b0-0001-7000-8000-000000000005");

    public static readonly Guid GlobexAdmin = new("0193a5b0-0002-7000-8000-000000000001");
    public static readonly Guid GlobexHr = new("0193a5b0-0002-7000-8000-000000000002");
    public static readonly Guid GlobexAyse = new("0193a5b0-0002-7000-8000-000000000003");
    public static readonly Guid GlobexMehmet = new("0193a5b0-0002-7000-8000-000000000004");
    public static readonly Guid GlobexManager = new("0193a5b0-0002-7000-8000-000000000005");
}
