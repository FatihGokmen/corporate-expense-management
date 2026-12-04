using System.Net;
using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Exceptions;
using Expense.Application.Abstractions;
using Expense.Domain.Expenses;
using Expense.Infrastructure.Persistence.Seed;
using Microsoft.Extensions.DependencyInjection;

namespace Expense.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public class ConcurrencyTests(ExpenseApiFactory factory)
{
    [Fact]
    public async Task Concurrent_approvals_one_wins_other_gets_409()
    {
        var ayse = factory.AcmeAyse();
        var expense = await ayse.CreateAsync(amount: 900m);
        await ayse.SubmitAsync(expense.Id);

        var responses = await Task.WhenAll(
            factory.AcmeHr().ApproveAsync(expense.Id),
            factory.AcmeManager().ApproveAsync(expense.Id));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Stale_write_is_rejected_by_row_version()
    {
        var ayse = factory.AcmeAyse();
        var expense = await ayse.CreateAsync(amount: 900m);
        await ayse.SubmitAsync(expense.Id);

        await using var first = factory.Services.CreateAsyncScope();
        await using var second = factory.Services.CreateAsyncScope();
        var firstCopy = await LoadAsync(first, expense.Id);
        var secondCopy = await LoadAsync(second, expense.Id);

        firstCopy.Approve(new Approver(SeedIds.AcmeHr, "HR", new HashSet<string> { "HR" }), DateTime.UtcNow);
        await first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);

        secondCopy.Reject(new Approver(SeedIds.AcmeManager, "Manager", new HashSet<string> { "HR", "Admin" }), "Bütçe aşıldığı için reddedildi", DateTime.UtcNow);
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            second.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None));
    }

    private static async Task<Domain.Expenses.Expense> LoadAsync(AsyncServiceScope scope, Guid id)
    {
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(SeedIds.AcmeTenant);
        var expense = await scope.ServiceProvider.GetRequiredService<IExpenseRepository>().GetWithHistoryAsync(id, CancellationToken.None);
        return expense ?? throw new InvalidOperationException("Expense not found.");
    }
}
