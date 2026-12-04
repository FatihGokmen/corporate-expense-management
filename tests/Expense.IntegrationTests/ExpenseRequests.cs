using System.Net;
using System.Net.Http.Json;
using BuildingBlocks.Application.Paging;
using Expense.Application.Expenses;

namespace Expense.IntegrationTests;

public static class ExpenseRequests
{
    public const string Url = "/api/v1/expenses";

    public static async Task<ExpenseDetailDto> CreateAsync(
        this HttpClient client,
        string category = "Travel",
        decimal amount = 1000m,
        string currency = "TRY",
        string description = "Müşteri ziyareti için ulaşım ve konaklama")
    {
        var response = await client.PostAsJsonAsync(Url, new { category, amount, currency, description });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ExpenseApiFactory.ReadAsync<ExpenseDetailDto>(response);
    }

    public static async Task<ExpenseDetailDto> SubmitAsync(this HttpClient client, Guid id)
    {
        var response = await client.PostAsync($"{Url}/{id}/submit", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ExpenseApiFactory.ReadAsync<ExpenseDetailDto>(response);
    }

    public static Task<HttpResponseMessage> ApproveAsync(this HttpClient client, Guid id) =>
        client.PostAsync($"{Url}/{id}/approve", null);

    public static async Task<PagedResult<ExpenseSummaryDto>> ListAsync(this HttpClient client, string query = "")
    {
        var response = await client.GetAsync($"{Url}?{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ExpenseApiFactory.ReadAsync<PagedResult<ExpenseSummaryDto>>(response);
    }
}
