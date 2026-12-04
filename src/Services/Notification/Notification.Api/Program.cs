using BuildingBlocks.Infrastructure.Messaging;
using BuildingBlocks.Web;
using BuildingBlocks.Web.Correlation;
using BuildingBlocks.Web.Logging;
using Microsoft.EntityFrameworkCore;
using Notification.Application;
using Notification.Infrastructure;
using Notification.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.UsePlatformSerilog("notification-service");

builder.Services
    .AddPlatformRequestContext()
    .AddPlatformErrorHandling()
    .AddNotificationApplication()
    .AddNotificationInfrastructure(builder.Configuration);

builder.Services.AddExpenseClient(builder.Configuration)
    .AddHttpMessageHandler<CorrelationIdDelegatingHandler>();

builder.Services.AddPlatformHealthChecks()
    .AddDbContextCheck<NotificationDbContext>("database", tags: [WebApplicationExtensions.ReadyTag])
    .AddRabbitMqCheck(WebApplicationExtensions.ReadyTag);

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<NotificationDbContext>().Database.MigrateAsync();
}

app.UsePlatformMiddleware();
app.MapPlatformHealthChecks();

await app.RunAsync();

/// <summary>Entry point, visible to integration tests.</summary>
public partial class Program;
