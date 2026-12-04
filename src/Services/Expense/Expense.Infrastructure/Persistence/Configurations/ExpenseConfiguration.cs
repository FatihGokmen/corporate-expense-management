namespace Expense.Infrastructure.Persistence.Configurations;

using Expense.Application.Expenses;
using Expense.Application.Expenses.Validators;
using Expense.Domain.Expenses;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public const string VersionProperty = "Version";

    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.ToTable("expenses");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();

        builder.Property(e => e.RequesterName).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Category).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Description).HasMaxLength(ExpenseDetailsRequestValidator<CreateExpenseRequest>.DescriptionMaxLength).IsRequired();
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Stage).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.AmountInTry).HasPrecision(18, 2);
        builder.Property(e => e.ExchangeRate).HasPrecision(18, 6);
        builder.Property(e => e.RejectionReason).HasMaxLength(RejectExpenseRequestValidator.ReasonMaxLength);

        // Money is a value object: stored in the expense row, no identity of its own.
        builder.ComplexProperty(e => e.Amount, money =>
        {
            money.Property(m => m.Amount).HasColumnName("Amount").HasPrecision(18, 2);
            money.Property(m => m.Currency).HasColumnName("Currency").HasConversion<string>().HasMaxLength(3);
        });

        // PostgreSQL's xmin system column changes on every update: a stale write fails instead of overwriting.
        builder.Property<uint>(VersionProperty).IsRowVersion();

        // Expenses are soft deleted, so the history must never be removed by a cascading delete.
        builder.HasMany(e => e.History)
            .WithOne()
            .HasForeignKey(h => h.ExpenseId)
            .OnDelete(DeleteBehavior.ClientNoAction);
        builder.Navigation(e => e.History).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(e => new { e.TenantId, e.CreatedAt });
        builder.HasIndex(e => e.RequesterId);
    }
}
