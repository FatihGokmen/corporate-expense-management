using BuildingBlocks.Domain;

namespace Expense.Domain.Expenses.Events;

public sealed record ExpenseSubmittedDomainEvent(Guid ExpenseId, Guid TenantId, DateTime OccurredAtUtc) : IDomainEvent;
