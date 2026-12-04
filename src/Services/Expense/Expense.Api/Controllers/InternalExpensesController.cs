namespace Expense.Api.Controllers;

using BuildingBlocks.Web.Authentication;
using Expense.Application.Expenses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>
/// Service-to-service endpoints. Callers use a client credentials token with the expense.internal scope
/// and name the tenant in the X-Tenant-Id header.
/// </summary>
[ApiController]
[Route("internal/v1/expenses")]
[Authorize(Policy = Policies.InternalService)]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class InternalExpensesController(IExpenseService expenses) : ControllerBase
{
    [HttpGet("{id:guid}")]
    [ProducesResponseType<InternalExpenseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InternalExpenseDto>> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await expenses.GetInternalAsync(id, cancellationToken));
}
