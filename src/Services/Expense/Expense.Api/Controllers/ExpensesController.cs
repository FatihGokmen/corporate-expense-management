namespace Expense.Api.Controllers;

using BuildingBlocks.Application.Paging;
using BuildingBlocks.Web.Authentication;
using Expense.Application.Expenses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/expenses")]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class ExpensesController(IExpenseService expenses, IExpenseApprovalService approvals) : ControllerBase
{
    /// <summary>Creates a draft expense for the signed-in employee.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.CanCreateExpense)]
    [ProducesResponseType<ExpenseDetailDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<HttpValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ExpenseDetailDto>> Create(CreateExpenseRequest request, CancellationToken cancellationToken)
    {
        var expense = await expenses.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = expense.Id }, expense);
    }

    /// <summary>Lists expenses visible to the caller: employees see their own, HR and Admin see the tenant's.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<ExpenseSummaryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<HttpValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<ExpenseSummaryDto>>> List(
        [FromQuery] ExpenseListQuery query,
        CancellationToken cancellationToken) =>
        Ok(await expenses.SearchAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ExpenseDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExpenseDetailDto>> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await expenses.GetAsync(id, cancellationToken));

    /// <summary>Changes a draft. Only the requester can change it.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<ExpenseDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<HttpValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExpenseDetailDto>> Update(
        Guid id,
        UpdateExpenseRequest request,
        CancellationToken cancellationToken) =>
        Ok(await expenses.UpdateAsync(id, request, cancellationToken));

    /// <summary>Deletes a draft (soft delete). Submitted expenses cannot be deleted.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await expenses.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>Sends a draft for approval; the amount is converted to TRY at the current rate.</summary>
    [HttpPost("{id:guid}/submit")]
    [ProducesResponseType<ExpenseDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExpenseDetailDto>> Submit(Guid id, CancellationToken cancellationToken) =>
        Ok(await expenses.SubmitAsync(id, cancellationToken));

    /// <summary>Approves the current stage: HR first, then Admin for amounts above 5,000 TRY.</summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(Policy = Policies.CanApprove)]
    [ProducesResponseType<ExpenseDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExpenseDetailDto>> Approve(Guid id, CancellationToken cancellationToken) =>
        Ok(await approvals.ApproveAsync(id, cancellationToken));

    /// <summary>Rejects the expense at the current stage. A reason of at least 10 characters is required.</summary>
    [HttpPost("{id:guid}/reject")]
    [Authorize(Policy = Policies.CanApprove)]
    [ProducesResponseType<ExpenseDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<HttpValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExpenseDetailDto>> Reject(
        Guid id,
        RejectExpenseRequest request,
        CancellationToken cancellationToken) =>
        Ok(await approvals.RejectAsync(id, request, cancellationToken));
}
