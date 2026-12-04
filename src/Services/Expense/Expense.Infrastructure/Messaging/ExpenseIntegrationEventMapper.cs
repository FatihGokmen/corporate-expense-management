namespace Expense.Infrastructure.Messaging;

using BuildingBlocks.Application.Messaging;
using BuildingBlocks.Domain;
using Expense.Domain.Expenses;
using Expense.Domain.Expenses.Events;
using Expense.IntegrationEvents;

/// <summary>
/// Decides which expense domain events leave the service and what they carry. Only the three events
/// other services rely on are published; everything else stays internal.
/// </summary>
public sealed class ExpenseIntegrationEventMapper : IIntegrationEventMapper
{
    public OutboundMessage? Map(IDomainEvent domainEvent, AggregateRoot source)
    {
        if (source is not Expense expense)
        {
            return null;
        }

        return domainEvent switch
        {
            ExpenseSubmittedDomainEvent => Message(
                ExpenseEventNames.Created,
                ExpenseMessageTypes.Created,
                new ExpenseCreated(
                    expense.Id,
                    expense.RequesterId,
                    expense.RequesterName,
                    expense.Amount.Amount,
                    expense.Amount.Currency.ToString(),
                    expense.AmountInTry ?? throw new InvalidOperationException("A submitted expense has an amount in TRY."),
                    expense.Category.ToString())),

            ExpenseApprovedDomainEvent approved => Message(
                ExpenseEventNames.Approved,
                ExpenseMessageTypes.Approved,
                new ExpenseApproved(expense.Id, expense.RequesterId, approved.ApprovedBy)),

            ExpenseRejectedDomainEvent rejected => Message(
                ExpenseEventNames.Rejected,
                ExpenseMessageTypes.Rejected,
                new ExpenseRejected(expense.Id, expense.RequesterId, rejected.RejectedBy, rejected.Reason)),

            _ => null,
        };
    }

    private static OutboundMessage Message(string routingKey, string type, object payload) =>
        new(ExpenseEventNames.Exchange, routingKey, type, payload);
}
