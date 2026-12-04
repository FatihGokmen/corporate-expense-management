namespace Expense.Infrastructure.Persistence;

using BuildingBlocks.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

/// <summary>Used only by the dotnet-ef tool to create migrations.</summary>
internal sealed class ExpenseDesignTimeDbContextFactory : IDesignTimeDbContextFactory<ExpenseDbContext>
{
    public ExpenseDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("EXPENSE_DB_CONNECTION")
            ?? "Host=localhost;Database=expense_db;Username=postgres;Password=postgres";

        var options = new DbContextOptionsBuilder<ExpenseDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new ExpenseDbContext(options, new NoTenant());
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;

        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant at design time.");
    }
}
