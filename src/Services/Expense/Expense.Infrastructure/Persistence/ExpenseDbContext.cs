namespace Expense.Infrastructure.Persistence;

using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Infrastructure.Messaging.Outbox;
using BuildingBlocks.Infrastructure.Persistence;
using Expense.Domain.Expenses;
using Microsoft.EntityFrameworkCore;

public sealed class ExpenseDbContext(DbContextOptions<ExpenseDbContext> options, ITenantContext tenantContext)
    : AppDbContext(options, tenantContext)
{
    public DbSet<Expense> Expenses => Set<Expense>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ExpenseDbContext).Assembly);
        modelBuilder.ApplyOutbox();
        base.OnModelCreating(modelBuilder);
    }
}
