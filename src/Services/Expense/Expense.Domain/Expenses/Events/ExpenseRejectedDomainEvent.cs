using BuildingBlocks.Domain;

namespace Expense.Domain.Expenses.Events;

public sealed record ExpenseRejectedDomainEvent(Guid ExpenseId, Guid TenantId, Guid RejectedBy, string Reason, DateTime OccurredAtUtc) : IDomainEvent;
