namespace Expense.Infrastructure.Persistence.Seed;

/// <summary>
/// Tenant and user ids of the demo data. They are the same values the Identity service seeds,
/// so the sample expenses belong to users who can sign in.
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
