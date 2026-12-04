namespace Expense.Infrastructure.Persistence.Configurations;

using Expense.Application.Expenses.Validators;
using Expense.Domain.Expenses;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

internal sealed class ApprovalHistoryConfiguration : IEntityTypeConfiguration<ApprovalHistoryEntry>
{
    public void Configure(EntityTypeBuilder<ApprovalHistoryEntry> builder)
    {
        builder.ToTable("approval_history");
        builder.HasKey(h => h.Id);

        // Ids are assigned by the domain; a new entry found through the navigation must be inserted, not updated.
        builder.Property(h => h.Id).ValueGeneratedNever();

        builder.Property(h => h.Stage).HasConversion<string>().HasMaxLength(20);
        builder.Property(h => h.Decision).HasConversion<string>().HasMaxLength(20);
        builder.Property(h => h.ActorName).HasMaxLength(200).IsRequired();
        builder.Property(h => h.Reason).HasMaxLength(RejectExpenseRequestValidator.ReasonMaxLength);
    }
}
