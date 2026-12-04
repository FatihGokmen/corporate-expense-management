using System.Text.Json;
using BuildingBlocks.Application.Messaging;
using Expense.IntegrationEvents;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Notification.Application.Abstractions;
using Notification.Application.Handlers;
using Notification.Domain;

namespace Notification.Tests;

public class HandlerTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid ExpenseId = Guid.NewGuid();
    private static readonly Guid RequesterId = Guid.NewGuid();

    private readonly Mock<IExpenseClient> _expenses = new();
    private readonly Mock<INotificationSender> _sender = new();
    private NotificationMessage? _sent;

    public HandlerTests()
    {
        _expenses.Setup(e => e.GetAsync(Tenant, ExpenseId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExpenseDetails(ExpenseId, RequesterId, "Ayşe Yılmaz", "Travel", 250m, "USD", 8500m, "Pending", null));
        _sender.Setup(s => s.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((m, _) => _sent = m)
            .Returns(Task.CompletedTask);
    }

    private static MessageEnvelope Envelope(string type, object payload) =>
        new(Guid.NewGuid(), type, DateTime.UtcNow, Tenant, "corr-1", JsonSerializer.SerializeToElement(payload, JsonSerializerOptions.Web));

    [Fact]
    public async Task Created_event_notifies_hr_role_with_expense_details()
    {
        var handler = new ExpenseCreatedHandler(_expenses.Object, _sender.Object, NullLogger<ExpenseCreatedHandler>.Instance);

        await handler.HandleAsync(
            Envelope(ExpenseMessageTypes.Created, new ExpenseCreated(ExpenseId, RequesterId, "Ayşe Yılmaz", 250m, "USD", 8500m, "Travel")),
            CancellationToken.None);

        Assert.NotNull(_sent);
        Assert.Equal(NotificationKind.ApprovalRequested, _sent.Kind);
        Assert.Equal("HR", _sent.Recipient.Role);
        Assert.Null(_sent.Recipient.UserId);
        Assert.Equal(Tenant, _sent.TenantId);
        Assert.Equal(ExpenseId, _sent.ExpenseId);
        Assert.Contains("Ayşe Yılmaz", _sent.Body, StringComparison.Ordinal);
        Assert.Contains("250.00 USD", _sent.Body, StringComparison.Ordinal);
        Assert.Contains("8500.00 TRY", _sent.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Approved_event_notifies_requester()
    {
        var handler = new ExpenseApprovedHandler(_expenses.Object, _sender.Object, NullLogger<ExpenseApprovedHandler>.Instance);

        await handler.HandleAsync(
            Envelope(ExpenseMessageTypes.Approved, new ExpenseApproved(ExpenseId, RequesterId, Guid.NewGuid())),
            CancellationToken.None);

        Assert.NotNull(_sent);
        Assert.Equal(RequesterId, _sent.Recipient.UserId);
        Assert.Contains("approved", _sent.Subject, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejected_event_includes_reason()
    {
        var handler = new ExpenseRejectedHandler(_expenses.Object, _sender.Object, NullLogger<ExpenseRejectedHandler>.Instance);

        await handler.HandleAsync(
            Envelope(ExpenseMessageTypes.Rejected, new ExpenseRejected(ExpenseId, RequesterId, Guid.NewGuid(), "Receipt is missing")),
            CancellationToken.None);

        Assert.NotNull(_sent);
        Assert.Equal(RequesterId, _sent.Recipient.UserId);
        Assert.Contains("Reason: Receipt is missing", _sent.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_expense_completes_without_sending()
    {
        var missingId = Guid.NewGuid();
        var handler = new ExpenseApprovedHandler(_expenses.Object, _sender.Object, NullLogger<ExpenseApprovedHandler>.Instance);

        await handler.HandleAsync(
            Envelope(ExpenseMessageTypes.Approved, new ExpenseApproved(missingId, RequesterId, Guid.NewGuid())),
            CancellationToken.None);

        _sender.Verify(s => s.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Expense_service_failure_is_rethrown_so_the_consumer_retries()
    {
        _expenses.Setup(e => e.GetAsync(Tenant, ExpenseId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("connection refused"));
        var handler = new ExpenseApprovedHandler(_expenses.Object, _sender.Object, NullLogger<ExpenseApprovedHandler>.Instance);

        await Assert.ThrowsAsync<HttpRequestException>(() => handler.HandleAsync(
            Envelope(ExpenseMessageTypes.Approved, new ExpenseApproved(ExpenseId, RequesterId, Guid.NewGuid())),
            CancellationToken.None));
    }

    [Fact]
    public void Recipient_requires_a_user_or_a_role()
    {
        Assert.Throws<ArgumentException>(() => Recipient.User(Guid.Empty));
        Assert.Throws<ArgumentException>(() => Recipient.InRole(" "));
    }
}
