using System.Net.Http.Json;
using System.Net;
using Expense.Infrastructure.Persistence.Seed;
using Expense.IntegrationEvents;

namespace Expense.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public class IntegrationEventTests(ExpenseApiFactory factory)
{
    [Fact]
    public async Task Submit_publishes_expense_created_with_tenant_and_correlation_id()
    {
        var ayse = factory.AcmeAyse();
        ayse.DefaultRequestHeaders.Add("X-Correlation-ID", "submit-flow-1");
        var expense = await ayse.CreateAsync(amount: 200m, currency: "USD");

        await ayse.SubmitAsync(expense.Id);

        var message = await factory.Publisher.WaitForAsync(ExpenseEventNames.Created, expense.Id);
        Assert.Equal(ExpenseMessageTypes.Created, message.Type);
        Assert.Equal(SeedIds.AcmeTenant, message.TenantId);
        Assert.Equal("submit-flow-1", message.CorrelationId);
        Assert.Equal(SeedIds.AcmeAyse, message.Payload.GetProperty("requesterId").GetGuid());
        Assert.Equal(6800m, message.Payload.GetProperty("amountInTry").GetDecimal());
    }

    [Fact]
    public async Task Creating_a_draft_publishes_nothing()
    {
        var expense = await factory.AcmeAyse().CreateAsync();

        await Task.Delay(1000);

        Assert.DoesNotContain(factory.Publisher.Published, p =>
            p.Message.Payload.GetProperty("expenseId").GetGuid() == expense.Id);
    }

    [Fact]
    public async Task Approval_publishes_expense_approved()
    {
        var expense = await factory.AcmeAyse().CreateAsync(amount: 500m);
        await factory.AcmeAyse().SubmitAsync(expense.Id);

        var response = await factory.AcmeHr().ApproveAsync(expense.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var message = await factory.Publisher.WaitForAsync(ExpenseEventNames.Approved, expense.Id);
        Assert.Equal(SeedIds.AcmeHr, message.Payload.GetProperty("approvedBy").GetGuid());
    }

    [Fact]
    public async Task Rejection_publishes_expense_rejected_with_reason()
    {
        var expense = await factory.AcmeAyse().CreateAsync(amount: 500m);
        await factory.AcmeAyse().SubmitAsync(expense.Id);

        var response = await factory.AcmeHr().PostAsJsonAsync(
            $"{ExpenseRequests.Url}/{expense.Id}/reject", new { reason = "Fatura eksik, lütfen ekleyin" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var message = await factory.Publisher.WaitForAsync(ExpenseEventNames.Rejected, expense.Id);
        Assert.Equal("Fatura eksik, lütfen ekleyin", message.Payload.GetProperty("reason").GetString());
    }
}
