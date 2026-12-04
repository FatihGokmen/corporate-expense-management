using System.Text.Json.Serialization;
using BuildingBlocks.Infrastructure.Messaging;
using BuildingBlocks.Web;
using BuildingBlocks.Web.Authentication;
using BuildingBlocks.Web.Logging;
using BuildingBlocks.Web.OpenApi;
using Expense.Application;
using Expense.Infrastructure;
using Expense.Infrastructure.Persistence;

const string ApiTitle = "Expense API";

var builder = WebApplication.CreateBuilder(args);

builder.UsePlatformSerilog("expense-api");

builder.Services
    .AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services
    .AddPlatformRequestContext()
    .AddPlatformErrorHandling()
    .AddPlatformAuthentication(builder.Configuration, audience: "expense-api")
    .AddPlatformOpenApi(ApiTitle, "Expense requests and their HR / Admin approval flow.")
    .AddExpenseApplication()
    .AddExpenseInfrastructure(builder.Configuration);

builder.Services
    .AddPlatformHealthChecks()
    .AddDbContextCheck<ExpenseDbContext>("expense-db", tags: [WebApplicationExtensions.ReadyTag])
    .AddRabbitMqCheck(WebApplicationExtensions.ReadyTag);

var app = builder.Build();

app.UsePlatformMiddleware();
app.UseAuthentication();
app.UseAuthorization();

app.MapPlatformHealthChecks();
app.MapPlatformApiReference(ApiTitle);
app.MapControllers();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await app.Services.InitializeExpenseDatabaseAsync(app.Lifetime.ApplicationStopping);
}

await app.RunAsync();
