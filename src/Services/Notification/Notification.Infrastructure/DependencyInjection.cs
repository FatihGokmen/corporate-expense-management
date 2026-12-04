using BuildingBlocks.Infrastructure.Messaging;
using Duende.AccessTokenManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Notification.Application.Abstractions;
using Notification.Infrastructure.Http;
using Notification.Infrastructure.Persistence;
using Notification.Infrastructure.Sending;

namespace Notification.Infrastructure;

public static class DependencyInjection
{
    private const string TokenClientName = "expense-service";

    public static IServiceCollection AddNotificationInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<NotificationDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("NotificationDb")));

        services.AddRabbitMqConsumer<NotificationDbContext>(configuration);
        services.AddSingleton<INotificationSender, LoggingNotificationSender>();
        return services;
    }

    /// <summary>
    /// Typed client for the Expense service: client credentials token, then the standard resilience
    /// pipeline (retry with backoff, attempt timeout, circuit breaker).
    /// </summary>
    public static IHttpClientBuilder AddExpenseClient(this IServiceCollection services, IConfiguration configuration)
    {
        var auth = configuration.GetSection(ServiceAuthOptions.SectionName).Get<ServiceAuthOptions>()
            ?? throw new InvalidOperationException($"Missing '{ServiceAuthOptions.SectionName}' configuration.");
        var expense = configuration.GetSection(ExpenseServiceOptions.SectionName).Get<ExpenseServiceOptions>()
            ?? throw new InvalidOperationException($"Missing '{ExpenseServiceOptions.SectionName}' configuration.");
        var tokenEndpoint = auth.TokenEndpoint ?? throw Missing(ServiceAuthOptions.SectionName, nameof(auth.TokenEndpoint));
        var baseUrl = expense.BaseUrl ?? throw Missing(ExpenseServiceOptions.SectionName, nameof(expense.BaseUrl));
        if (string.IsNullOrWhiteSpace(auth.ClientSecret))
        {
            throw Missing(ServiceAuthOptions.SectionName, nameof(auth.ClientSecret));
        }

        services.AddDistributedMemoryCache();
        services.AddClientCredentialsTokenManagement()
            .AddClient(TokenClientName, client =>
            {
                client.TokenEndpoint = tokenEndpoint;
                client.ClientId = ClientId.Parse(auth.ClientId);
                client.ClientSecret = ClientSecret.Parse(auth.ClientSecret);
                client.Scope = Scope.Parse(auth.Scope);
            });

        var builder = services.AddHttpClient<IExpenseClient, ExpenseClient>(client => client.BaseAddress = baseUrl)
            .AddClientCredentialsTokenHandler(ClientCredentialsClientName.Parse(TokenClientName));
        builder.AddStandardResilienceHandler(options =>
        {
            options.AttemptTimeout.Timeout = expense.Timeout;
        });
        return builder;
    }

    private static InvalidOperationException Missing(string section, string key) =>
        new($"'{section}:{key}' must be configured.");
}
