namespace Expense.Infrastructure;

using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Infrastructure.Messaging;
using BuildingBlocks.Infrastructure.Messaging.Outbox;
using BuildingBlocks.Infrastructure.Persistence;
using BuildingBlocks.Infrastructure.Persistence.Interceptors;
using Expense.Application.Abstractions;
using Expense.Domain.Expenses;
using Expense.Infrastructure.ExchangeRates;
using Expense.Infrastructure.Messaging;
using Expense.Infrastructure.Persistence;
using Expense.Infrastructure.Persistence.Repositories;
using Expense.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

public static class DependencyInjection
{
    public const string ConnectionStringName = "ExpenseDb";

    /// <summary>
    /// Registers persistence, the outbox with its RabbitMQ publisher and the exchange rate provider. The host provides <see cref="ITenantContext"/>,
    /// <see cref="ITenantContextSetter"/> and <see cref="ICurrentUser"/>.
    /// </summary>
    public static IServiceCollection AddExpenseInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<TenantGuardInterceptor>();
        services.AddScoped<SoftDeleteInterceptor>();
        services.AddScoped<AuditingInterceptor>();

        services.AddDbContext<ExpenseDbContext>((sp, options) => options
            .UseNpgsql(connectionString)
            .AddInterceptors(
                sp.GetRequiredService<TenantGuardInterceptor>(),
                sp.GetRequiredService<SoftDeleteInterceptor>(),
                sp.GetRequiredService<AuditingInterceptor>(),
                sp.GetRequiredService<DomainEventsToOutboxInterceptor>()));

        // Domain events become outbox rows in the same transaction; the dispatcher publishes them to RabbitMQ.
        services.AddRabbitMqPublisher(configuration);
        services.AddOutbox<ExpenseDbContext, ExpenseIntegrationEventMapper>(configuration);

        services.AddScoped<IUnitOfWork, UnitOfWork<ExpenseDbContext>>();
        services.AddScoped<IExpenseRepository, ExpenseRepository>();
        services.AddScoped<ExpenseSeeder>();

        var rates = configuration.GetSection(ConfiguredExchangeRateProvider.SectionName).Get<Dictionary<Currency, decimal>>() ?? [];
        services.AddSingleton<IExchangeRateProvider>(new ConfiguredExchangeRateProvider(rates));

        return services;
    }

    /// <summary>Applies pending migrations and seeds the demo data.</summary>
    public static async Task InitializeExpenseDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<ExpenseDbContext>();
        await db.Database.MigrateAsync(cancellationToken);

        await scope.ServiceProvider.GetRequiredService<ExpenseSeeder>().SeedAsync(cancellationToken);
    }
}
