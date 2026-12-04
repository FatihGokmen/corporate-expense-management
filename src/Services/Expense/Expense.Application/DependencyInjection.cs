namespace Expense.Application;

using Expense.Application.Expenses;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

public static class DependencyInjection
{
    public static IServiceCollection AddExpenseApplication(this IServiceCollection services)
    {
        services.AddScoped<IExpenseService, ExpenseService>();
        services.AddScoped<IExpenseApprovalService, ExpenseApprovalService>();
        services.AddValidatorsFromAssemblyContaining<ExpenseService>(ServiceLifetime.Singleton);

        return services;
    }
}
