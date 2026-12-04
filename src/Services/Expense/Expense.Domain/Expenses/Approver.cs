namespace Expense.Domain.Expenses;

/// <summary>
/// The user making an approval decision, as seen by the domain.
/// </summary>
public sealed record Approver(Guid UserId, string Name, IReadOnlySet<string> Roles);
