using BuildingBlocks.Application.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Notification.Application.Handlers;

namespace Notification.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddNotificationApplication(this IServiceCollection services)
    {
        services.AddScoped<IMessageHandler, ExpenseCreatedHandler>();
        services.AddScoped<IMessageHandler, ExpenseApprovedHandler>();
        services.AddScoped<IMessageHandler, ExpenseRejectedHandler>();
        return services;
    }
}
