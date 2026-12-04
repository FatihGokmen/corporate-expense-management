namespace Expense.Infrastructure.Persistence.Seed;

using BuildingBlocks.Application;
using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Infrastructure.Persistence;
using Expense.Application.Abstractions;
using Expense.Domain.Expenses;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// Sample expenses in every approval state. Each tenant is seeded only while it has no expenses at all,
/// so running it on every start is safe. States are reached through the domain methods, as in real use.
/// </summary>
public sealed class ExpenseSeeder(
    ExpenseDbContext db,
    ITenantContextSetter tenantContext,
    IExchangeRateProvider exchangeRates,
    TimeProvider timeProvider)
{
    private static readonly Approver AcmeHr = new(SeedIds.AcmeHr, "Burak Demir", new HashSet<string> { Roles.Hr });
    private static readonly Approver AcmeAdmin = new(SeedIds.AcmeAdmin, "Selin Kaya", new HashSet<string> { Roles.Admin });

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        await SeedTenantAsync(SeedIds.AcmeTenant, AcmeExpensesAsync, cancellationToken);
        await SeedTenantAsync(SeedIds.GlobexTenant, GlobexExpensesAsync, cancellationToken);
    }

    private async Task SeedTenantAsync(
        Guid tenantId,
        Func<CancellationToken, Task<IReadOnlyList<Expense>>> createExpenses,
        CancellationToken cancellationToken)
    {
        tenantContext.SetTenant(tenantId);

        if (await db.Expenses.IgnoreQueryFilters([AppDbContext.SoftDeleteFilter]).AnyAsync(cancellationToken))
        {
            return;
        }

        foreach (var expense in await createExpenses(cancellationToken))
        {
            // Sample data must not produce notifications.
            expense.ClearDomainEvents();
            db.Expenses.Add(expense);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<Expense>> AcmeExpensesAsync(CancellationToken cancellationToken)
    {
        var draft = Create(SeedIds.AcmeAyse, "Ayşe Yılmaz", ExpenseCategory.Travel, 1200m, Currency.TRY,
            "Ankara müşteri ziyareti için otobüs ve konaklama gideri");

        var awaitingHr = Create(SeedIds.AcmeAyse, "Ayşe Yılmaz", ExpenseCategory.Supplies, 3500m, Currency.TRY,
            "Yeni başlayan ekip arkadaşları için klavye ve monitör alımı");
        await SubmitAsync(awaitingHr, cancellationToken);

        var awaitingAdmin = Create(SeedIds.AcmeMehmet, "Mehmet Çelik", ExpenseCategory.Training, 200m, Currency.USD,
            "Bulut mimarisi çevrim içi sertifika eğitimi kayıt ücreti");
        await SubmitAsync(awaitingAdmin, cancellationToken);
        awaitingAdmin.Approve(AcmeHr, Now);

        var approved = Create(SeedIds.AcmeMehmet, "Mehmet Çelik", ExpenseCategory.Other, 800m, Currency.TRY,
            "Ekip toplantısı sonrası öğle yemeği ve ikram masrafı");
        await SubmitAsync(approved, cancellationToken);
        approved.Approve(AcmeHr, Now);

        var rejected = Create(SeedIds.AcmeAyse, "Ayşe Yılmaz", ExpenseCategory.Travel, 2000m, Currency.EUR,
            "Berlin fuarı için uçak bileti ve dört gecelik otel");
        await SubmitAsync(rejected, cancellationToken);
        rejected.Approve(AcmeHr, Now);
        rejected.Reject(AcmeAdmin, "Fuar katılımı bu yıl bütçe planında yer almıyor.", Now);

        return [draft, awaitingHr, awaitingAdmin, approved, rejected];
    }

    private async Task<IReadOnlyList<Expense>> GlobexExpensesAsync(CancellationToken cancellationToken)
    {
        var awaitingHr = Create(SeedIds.GlobexAyse, "Ayşe Arslan", ExpenseCategory.Supplies, 1000m, Currency.TRY,
            "Depo ekibi için iş güvenliği eldiveni ve yelek alımı");
        await SubmitAsync(awaitingHr, cancellationToken);

        return [awaitingHr];
    }

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    private static Expense Create(
        Guid requesterId,
        string requesterName,
        ExpenseCategory category,
        decimal amount,
        Currency currency,
        string description) =>
        Expense.Create(requesterId, requesterName, category, new Money(amount, currency), description);

    private async Task SubmitAsync(Expense expense, CancellationToken cancellationToken)
    {
        var rate = await exchangeRates.GetRateToTryAsync(expense.Amount.Currency, cancellationToken);
        expense.Submit(expense.RequesterId, rate, Now);
    }
}
