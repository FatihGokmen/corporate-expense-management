using BuildingBlocks.Application.Messaging;
using BuildingBlocks.Infrastructure.Messaging.Inbox;
using BuildingBlocks.Infrastructure.Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace BuildingBlocks.Infrastructure.Messaging;

public static class MessagingServiceCollectionExtensions
{
    public static IServiceCollection AddRabbitMq(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.TryAddSingleton<RabbitMqConnectionProvider>();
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

    /// <summary>
    /// Registers the queue consumer and its inbox. The DbContext must call
    /// <see cref="InboxModelBuilderExtensions.ApplyInbox"/>; handlers are added with <see cref="AddMessageHandler{THandler}"/>.
    /// </summary>
    public static IServiceCollection AddRabbitMqConsumer<TContext>(this IServiceCollection services, IConfiguration configuration)
        where TContext : DbContext
    {
        services.AddRabbitMq(configuration);
        services.Configure<RabbitMqConsumerOptions>(configuration.GetSection(RabbitMqConsumerOptions.SectionName));
        services.Configure<InboxOptions>(configuration.GetSection(InboxOptions.SectionName));
        services.AddScoped<IInboxStore, EfInboxStore<TContext>>();
        services.AddHostedService<RabbitMqConsumer>();
        services.AddHostedService<InboxCleanupService<TContext>>();
        return services;
    }

    public static IServiceCollection AddMessageHandler<THandler>(this IServiceCollection services)
        where THandler : class, IMessageHandler
    {
        services.AddScoped<IMessageHandler, THandler>();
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
