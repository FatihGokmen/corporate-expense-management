using BuildingBlocks.Domain;
using Expense.IntegrationEvents;
using Microsoft.Extensions.Logging;
using Notification.Application.Abstractions;
using Notification.Domain;

namespace Notification.Application.Handlers;

/// <summary>A request was submitted: HR is the first approver for every amount.</summary>
public sealed class ExpenseCreatedHandler(IExpenseClient expenses, INotificationSender sender, ILogger<ExpenseCreatedHandler> logger)
    : ExpenseNotificationHandler<ExpenseCreated>(expenses, sender, logger)
{
    public override string MessageType => ExpenseMessageTypes.Created;

    protected override Guid ExpenseIdOf(ExpenseCreated integrationEvent) => integrationEvent.ExpenseId;

    protected override NotificationMessage Compose(Guid tenantId, ExpenseCreated integrationEvent, ExpenseDetails expense) =>
        new(tenantId, NotificationKind.ApprovalRequested, Recipient.InRole(Roles.Hr), NotificationTemplates.CreatedSubject(expense),
            NotificationTemplates.CreatedBody(expense), expense.Id);
}

public sealed class ExpenseApprovedHandler(IExpenseClient expenses, INotificationSender sender, ILogger<ExpenseApprovedHandler> logger)
    : ExpenseNotificationHandler<ExpenseApproved>(expenses, sender, logger)
{
    public override string MessageType => ExpenseMessageTypes.Approved;

    protected override Guid ExpenseIdOf(ExpenseApproved integrationEvent) => integrationEvent.ExpenseId;

    protected override NotificationMessage Compose(Guid tenantId, ExpenseApproved integrationEvent, ExpenseDetails expense) =>
        new(tenantId, NotificationKind.ExpenseApproved, Recipient.User(integrationEvent.RequesterId), NotificationTemplates.ApprovedSubject(expense),
            NotificationTemplates.ApprovedBody(expense), expense.Id);
}

public sealed class ExpenseRejectedHandler(IExpenseClient expenses, INotificationSender sender, ILogger<ExpenseRejectedHandler> logger)
    : ExpenseNotificationHandler<ExpenseRejected>(expenses, sender, logger)
{
    public override string MessageType => ExpenseMessageTypes.Rejected;

    protected override Guid ExpenseIdOf(ExpenseRejected integrationEvent) => integrationEvent.ExpenseId;

    protected override NotificationMessage Compose(Guid tenantId, ExpenseRejected integrationEvent, ExpenseDetails expense) =>
        new(tenantId, NotificationKind.ExpenseRejected, Recipient.User(integrationEvent.RequesterId), NotificationTemplates.RejectedSubject(expense),
            NotificationTemplates.RejectedBody(expense, integrationEvent.Reason), expense.Id);
}
