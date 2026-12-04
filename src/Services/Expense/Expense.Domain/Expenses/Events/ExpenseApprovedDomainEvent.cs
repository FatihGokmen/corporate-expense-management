using BuildingBlocks.Domain;

namespace Expense.Domain.Expenses.Events;

public sealed record ExpenseApprovedDomainEvent(Guid ExpenseId, Guid TenantId, Guid ApprovedBy, DateTime OccurredAtUtc) : IDomainEvent;
