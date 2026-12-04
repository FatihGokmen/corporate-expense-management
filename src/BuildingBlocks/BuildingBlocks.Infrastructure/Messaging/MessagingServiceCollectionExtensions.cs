using BuildingBlocks.Application.Messaging;
using BuildingBlocks.Infrastructure.Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace BuildingBlocks.Infrastructure.Messaging;

public static class MessagingServiceCollectionExtensions
{
    public static IServiceCollection AddRabbitMq(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.AddSingleton<RabbitMqConnectionProvider>();
        return services;
    }

    public static IServiceCollection AddRabbitMqPublisher(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddRabbitMq(configuration);
        services.AddSingleton<IMessagePublisher, RabbitMqPublisher>();
        return services;
    }

    /// <summary>
    /// Registers the outbox: the interceptor that stores domain events and the background dispatcher.
    /// The DbContext must call <see cref="OutboxModelBuilderExtensions.ApplyOutbox"/> and add
    /// <see cref="DomainEventsToOutboxInterceptor"/> to its interceptors.
    /// </summary>
    public static IServiceCollection AddOutbox<TContext, TMapper>(this IServiceCollection services, IConfiguration configuration)
        where TContext : DbContext
        where TMapper : class, IIntegrationEventMapper
    {
        services.Configure<OutboxOptions>(configuration.GetSection(OutboxOptions.SectionName));
        services.AddScoped<IIntegrationEventMapper, TMapper>();
        services.AddScoped<DomainEventsToOutboxInterceptor>();
        services.AddHostedService<OutboxDispatcher<TContext>>();
        return services;
    }

    public static IHealthChecksBuilder AddRabbitMqCheck(this IHealthChecksBuilder builder, params string[] tags) =>
        builder.AddCheck<RabbitMqHealthCheck>("rabbitmq", tags: tags);
}

internal sealed class RabbitMqHealthCheck(RabbitMqConnectionProvider connectionProvider) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var connection = await connectionProvider.GetConnectionAsync(cancellationToken);
            return connection.IsOpen ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Connection is closed.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("RabbitMQ is not reachable.", ex);
        }
    }
}
