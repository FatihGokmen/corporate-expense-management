using System.Net;
using System.Net.Http.Json;
using Expense.Application.Expenses;
using Expense.Domain.Expenses;
using Expense.Infrastructure.Persistence;
using Expense.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Expense.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public class ExpenseFlowTests(ExpenseApiFactory factory)
{
    [Fact]
    public async Task Full_flow_create_submit_hr_approve_admin_approve()
    {
        var ayse = factory.AcmeAyse();

        var created = await ayse.CreateAsync("Training", 200m, "USD", "Yazılım mimarisi eğitimi katılım ücreti");
        var submitted = await ayse.SubmitAsync(created.Id);
        var hrResponse = await factory.AcmeHr().ApproveAsync(created.Id);
        var afterHr = await ExpenseApiFactory.ReadAsync<ExpenseDetailDto>(hrResponse);
        var adminResponse = await factory.AcmeAdmin().ApproveAsync(created.Id);
        var final = await ExpenseApiFactory.ReadAsync<ExpenseDetailDto>(adminResponse);

        Assert.Equal(ExpenseStatus.Draft, created.Status);
        Assert.Equal(6800m, submitted.AmountInTry);
        Assert.Equal(ApprovalStage.AwaitingHr, submitted.Stage);
        Assert.Equal(ApprovalStage.AwaitingAdmin, afterHr.Stage);
        Assert.Equal(ExpenseStatus.Approved, final.Status);
        Assert.Equal(2, final.History.Count);
    }

    [Fact]
    public async Task Created_expense_has_location_header()
    {
        var response = await factory.AcmeAyse().PostAsJsonAsync(ExpenseRequests.Url, new
        {
            category = "Supplies",
            amount = 250.50m,
            currency = "TRY",
            description = "Ofis için kırtasiye ve toner alımı",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await ExpenseApiFactory.ReadAsync<ExpenseDetailDto>(response);
        Assert.EndsWith($"/api/v1/expenses/{created.Id}", response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Reject_without_reason_returns_400()
    {
        var ayse = factory.AcmeAyse();
        var expense = await ayse.CreateAsync();
        await ayse.SubmitAsync(expense.Id);

        var response = await factory.AcmeHr().PostAsJsonAsync($"{ExpenseRequests.Url}/{expense.Id}/reject", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Reject_with_short_reason_returns_400()
    {
        var ayse = factory.AcmeAyse();
        var expense = await ayse.CreateAsync();
        await ayse.SubmitAsync(expense.Id);

        var response = await factory.AcmeHr().PostAsJsonAsync($"{ExpenseRequests.Url}/{expense.Id}/reject", new { reason = "Pahalıdır" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Personnel_cannot_approve()
    {
        var expense = await factory.AcmeAyse().CreateAsync();
        await factory.AcmeAyse().SubmitAsync(expense.Id);
        var mehmet = factory.ClientFor(SeedIds.AcmeTenant, SeedIds.AcmeMehmet, "Personnel");

        var response = await mehmet.ApproveAsync(expense.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Deleted_draft_is_not_listed_and_row_still_exists()
    {
        var ayse = factory.AcmeAyse();
        var expense = await ayse.CreateAsync();

        var delete = await ayse.DeleteAsync($"{ExpenseRequests.Url}/{expense.Id}");
        var get = await ayse.GetAsync($"{ExpenseRequests.Url}/{expense.Id}");
        var list = await ayse.ListAsync("pageSize=100");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.DoesNotContain(list.Items, e => e.Id == expense.Id);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ExpenseDbContext>();
        var row = await db.Expenses.IgnoreQueryFilters().SingleAsync(e => e.Id == expense.Id);
        Assert.True(row.IsDeleted);
        Assert.Equal(SeedIds.AcmeAyse, row.DeletedBy);
    }

    [Fact]
    public async Task Filtering_by_status_category_date_and_paging_works()
    {
        // A new user keeps this test independent of the other tests' data.
        var user = factory.ClientFor(SeedIds.AcmeTenant, Guid.CreateVersion7(), "Personnel");
        var travel1 = await user.CreateAsync("Travel");
        await user.CreateAsync("Travel");
        await user.CreateAsync("Supplies");
        await user.SubmitAsync(travel1.Id);
        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1).ToString("yyyy-MM-dd");

        var all = await user.ListAsync();
        var travel = await user.ListAsync("category=Travel");
        var pendingTravel = await user.ListAsync("category=Travel&status=Pending");
        var firstPage = await user.ListAsync("pageSize=2&page=1");
        var secondPage = await user.ListAsync("pageSize=2&page=2");
        var createdToday = await user.ListAsync($"from={today}&to={today}");
        var createdTomorrow = await user.ListAsync($"from={tomorrow}");

        Assert.Equal(3, all.TotalCount);
        Assert.Equal(2, travel.TotalCount);
        Assert.Equal(travel1.Id, Assert.Single(pendingTravel.Items).Id);
        Assert.Equal(2, firstPage.Items.Count);
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Single(secondPage.Items);
        Assert.Equal(3, createdToday.TotalCount);
        Assert.Equal(0, createdTomorrow.TotalCount);
    }

    [Fact]
    public async Task Invalid_list_query_returns_400()
    {
        var response = await factory.AcmeHr().GetAsync($"{ExpenseRequests.Url}?pageSize=101");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Seed_data_is_visible_to_hr()
    {
        var list = await factory.AcmeHr().ListAsync("pageSize=100");

        Assert.Contains(list.Items, e => e.RequesterId == SeedIds.AcmeMehmet && e.Stage == ApprovalStage.AwaitingAdmin);
        Assert.Contains(list.Items, e => e.Status == ExpenseStatus.Draft && e.RequesterId != SeedIds.AcmeHr);
    }

    [Fact]
    public async Task Hr_and_admin_see_someone_elses_draft_in_list_and_detail()
    {
        var draft = await factory.AcmeAyse().CreateAsync();

        foreach (var client in new[] { factory.AcmeHr(), factory.AcmeAdmin() })
        {
            var drafts = await client.ListAsync("status=Draft&pageSize=100");
            var detail = await client.GetAsync($"{ExpenseRequests.Url}/{draft.Id}");

            Assert.Contains(drafts.Items, e => e.Id == draft.Id);
            Assert.All(drafts.Items, e => Assert.Equal(ExpenseStatus.Draft, e.Status));
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        }
    }

    [Fact]
    public async Task Hr_cannot_change_delete_or_submit_someone_elses_draft()
    {
        var draft = await factory.AcmeAyse().CreateAsync();
        var hr = factory.AcmeHr();

        var update = await hr.PutAsJsonAsync(
            $"{ExpenseRequests.Url}/{draft.Id}",
            new { category = "Other", amount = 1m, currency = "TRY", description = "İK tarafından değiştirilmeye çalışılan taslak" });
        var delete = await hr.DeleteAsync($"{ExpenseRequests.Url}/{draft.Id}");
        var submit = await hr.PostAsync($"{ExpenseRequests.Url}/{draft.Id}/submit", null);
        var stored = await ExpenseApiFactory.ReadAsync<ExpenseDetailDto>(
            await factory.AcmeAyse().GetAsync($"{ExpenseRequests.Url}/{draft.Id}"));

        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, submit.StatusCode);
        Assert.Equal(ExpenseStatus.Draft, stored.Status);
        Assert.Equal(draft.Description, stored.Description);
    }

    [Fact]
    public async Task Personnel_still_sees_only_own_expenses()
    {
        var list = await factory.AcmeAyse().ListAsync("pageSize=100");

        Assert.NotEmpty(list.Items);
        Assert.All(list.Items, e => Assert.Equal(SeedIds.AcmeAyse, e.RequesterId));
    }
}
