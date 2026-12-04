using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Notification.Application.Abstractions;

namespace Notification.Infrastructure.Http;

/// <summary>
/// Calls the internal endpoint of the Expense service. Authentication (client credentials token),
/// retries, timeouts and the circuit breaker are added as HTTP handlers at registration.
/// </summary>
public sealed class ExpenseClient(HttpClient httpClient) : IExpenseClient
{
    public const string TenantHeader = "X-Tenant-Id";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task<ExpenseDetails?> GetAsync(Guid tenantId, Guid expenseId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"internal/v1/expenses/{expenseId}", UriKind.Relative));
        request.Headers.Add(TenantHeader, tenantId.ToString());

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ExpenseDetails>(JsonOptions, cancellationToken);
    }
}
