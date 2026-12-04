using System.Net;
using System.Text;
using Notification.Infrastructure.Http;

namespace Notification.Tests;

public class ExpenseClientTests
{
    private sealed class StubHandler(HttpStatusCode status, string body = "") : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
        }
    }

    private static ExpenseClient Client(StubHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://expense/") });

    [Fact]
    public async Task Sends_tenant_header_to_internal_endpoint_and_reads_string_enums()
    {
        var tenant = Guid.NewGuid();
        var id = Guid.NewGuid();
        var handler = new StubHandler(HttpStatusCode.OK, $$"""
            {"id":"{{id}}","tenantId":"{{tenant}}","requesterId":"{{Guid.NewGuid()}}","requesterName":"Mehmet",
             "category":"Meal","amount":120.5,"currency":"TRY","amountInTry":120.5,"status":"Pending","rejectionReason":null}
            """);

        var details = await Client(handler).GetAsync(tenant, id, CancellationToken.None);

        Assert.Equal($"http://expense/internal/v1/expenses/{id}", handler.Request!.RequestUri!.ToString());
        Assert.Equal(tenant.ToString(), handler.Request.Headers.GetValues(ExpenseClient.TenantHeader).Single());
        Assert.NotNull(details);
        Assert.Equal("Meal", details.Category);
        Assert.Equal(120.5m, details.Amount);
    }

    [Fact]
    public async Task Not_found_returns_null()
    {
        var details = await Client(new StubHandler(HttpStatusCode.NotFound)).GetAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.Null(details);
    }

    [Fact]
    public async Task Server_error_throws()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Client(new StubHandler(HttpStatusCode.InternalServerError)).GetAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None));
    }
}
