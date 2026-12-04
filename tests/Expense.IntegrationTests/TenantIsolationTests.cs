using System.Net;
using Expense.Application.Expenses;
using Expense.Infrastructure.Persistence.Seed;

namespace Expense.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public class TenantIsolationTests(ExpenseApiFactory factory)
{
    [Fact]
    public async Task Acme_user_cannot_list_or_get_globex_expense()
    {
        var globexExpense = await factory.GlobexAyse().CreateAsync();
        await factory.GlobexAyse().SubmitAsync(globexExpense.Id);
        var acmeHr = factory.AcmeHr();

        var list = await acmeHr.ListAsync("pageSize=100");
        var get = await acmeHr.GetAsync($"{ExpenseRequests.Url}/{globexExpense.Id}");

        Assert.DoesNotContain(list.Items, e => e.Id == globexExpense.Id);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
    }

    [Fact]
    public async Task User_token_with_foreign_x_tenant_id_header_still_sees_own_tenant_only()
    {
        var globexExpense = await factory.GlobexAyse().CreateAsync();
        await factory.GlobexAyse().SubmitAsync(globexExpense.Id);
        var acmeHr = factory.AcmeHr();
        acmeHr.DefaultRequestHeaders.Add("X-Tenant-Id", SeedIds.GlobexTenant.ToString());

        var list = await acmeHr.ListAsync("pageSize=100");
        var get = await acmeHr.GetAsync($"{ExpenseRequests.Url}/{globexExpense.Id}");

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.DoesNotContain(list.Items, e => e.Id == globexExpense.Id);
        Assert.NotEmpty(list.Items);
    }

    [Fact]
    public async Task Internal_endpoint_requires_internal_scope()
    {
        var expense = await factory.AcmeAyse().CreateAsync();

        var response = await factory.AcmeHr().GetAsync($"/internal/v1/expenses/{expense.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Internal_endpoint_reads_tenant_from_header()
    {
        var expense = await factory.GlobexAyse().CreateAsync();
        var url = $"/internal/v1/expenses/{expense.Id}";

        var ownTenant = await factory.ServiceClient(SeedIds.GlobexTenant).GetAsync(url);
        var otherTenant = await factory.ServiceClient(SeedIds.AcmeTenant).GetAsync(url);
        var noTenant = await factory.ServiceClient(null).GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, ownTenant.StatusCode);
        var dto = await ExpenseApiFactory.ReadAsync<InternalExpenseDto>(ownTenant);
        Assert.Equal(SeedIds.GlobexTenant, dto.TenantId);
        Assert.Equal(HttpStatusCode.NotFound, otherTenant.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, noTenant.StatusCode);
    }

    [Fact]
    public async Task Service_token_cannot_use_user_endpoints()
    {
        var response = await factory.ServiceClient(SeedIds.AcmeTenant).GetAsync(ExpenseRequests.Url);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Request_without_token_is_unauthorized()
    {
        var response = await factory.CreateClient().GetAsync(ExpenseRequests.Url);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
