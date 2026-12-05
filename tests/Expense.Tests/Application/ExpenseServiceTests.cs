namespace Expense.Tests.Application;

using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Exceptions;
using BuildingBlocks.Application.Paging;
using Expense.Application.Abstractions;
using Expense.Application.Expenses;
using Expense.Application.Expenses.Validators;
using Expense.Domain.Expenses;
using FluentValidation;
using Moq;

public class ExpenseServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    private const string ValidDescription = "Train tickets for the Ankara customer visit";

    private readonly Mock<IExpenseRepository> _repository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICurrentUser> _user = new();
    private readonly Mock<IExchangeRateProvider> _rates = new();
    private readonly Mock<TimeProvider> _clock = new();
    private readonly Guid _userId = Guid.NewGuid();

    public ExpenseServiceTests()
    {
        _clock.Setup(c => c.GetUtcNow()).Returns(Now);
        _user.Setup(u => u.UserId).Returns(_userId);
        _user.Setup(u => u.Name).Returns("Ayse Yilmaz");
        ActAs("Personnel");
    }

    private void ActAs(params string[] roles)
    {
        var set = roles.ToHashSet();
        _user.Setup(u => u.Roles).Returns(set);
        _user.Setup(u => u.IsInRole(It.IsAny<string>())).Returns<string>(set.Contains);
    }

    private ExpenseService CreateService() => new(
        _repository.Object,
        _unitOfWork.Object,
        _user.Object,
        _rates.Object,
        _clock.Object,
        new CreateExpenseRequestValidator(),
        new UpdateExpenseRequestValidator(),
        new ExpenseListQueryValidator());

    private void Stored(Expense expense) =>
        _repository.Setup(r => r.GetWithHistoryAsync(expense.Id, It.IsAny<CancellationToken>())).ReturnsAsync(expense);

    private static Expense DraftOf(Guid requesterId, decimal amount = 200m, Currency currency = Currency.USD) =>
        Expense.Create(requesterId, "Someone", ExpenseCategory.Travel, new Money(amount, currency), ValidDescription);

    [Fact]
    public async Task Create_with_invalid_request_saves_nothing()
    {
        await Assert.ThrowsAsync<ValidationException>(() => CreateService().CreateAsync(
            new CreateExpenseRequest(ExpenseCategory.Travel, 100m, Currency.TRY, "too short"), CancellationToken.None));

        _repository.Verify(r => r.AddAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_saves_draft_through_unit_of_work()
    {
        var result = await CreateService().CreateAsync(
            new CreateExpenseRequest(ExpenseCategory.Travel, 100m, Currency.TRY, ValidDescription),
            CancellationToken.None);

        Assert.Equal(ExpenseStatus.Draft, result.Status);
        Assert.Equal(_userId, result.RequesterId);
        Assert.Equal("Ayse Yilmaz", result.RequesterName);
        _repository.Verify(r => r.AddAsync(It.Is<Expense>(e => e.Id == result.Id), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Submit_uses_rate_from_provider()
    {
        var expense = DraftOf(_userId, 200m, Currency.USD);
        Stored(expense);
        _rates.Setup(r => r.GetRateToTryAsync(Currency.USD, It.IsAny<CancellationToken>())).ReturnsAsync(34m);

        var result = await CreateService().SubmitAsync(expense.Id, CancellationToken.None);

        Assert.Equal(ExpenseStatus.Pending, result.Status);
        Assert.Equal(ApprovalStage.AwaitingHr, result.Stage);
        Assert.Equal(6800m, result.AmountInTry);
        Assert.Equal(34m, result.ExchangeRate);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Personnel_search_is_limited_to_own_expenses()
    {
        ExpenseSearchCriteria? criteria = null;
        _repository
            .Setup(r => r.SearchAsync(It.IsAny<ExpenseSearchCriteria>(), It.IsAny<CancellationToken>()))
            .Callback<ExpenseSearchCriteria, CancellationToken>((c, _) => criteria = c)
            .ReturnsAsync(new PagedResult<Expense>([DraftOf(_userId)], 1, 20, 1));

        var result = await CreateService().SearchAsync(new ExpenseListQuery(), CancellationToken.None);

        Assert.Single(result.Items);
        Assert.Equal(_userId, criteria!.OnlyRequesterId);
        Assert.Equal(_userId, criteria.ViewerId);
    }

    [Fact]
    public async Task Hr_search_sees_all_but_others_drafts()
    {
        ActAs("HR");
        ExpenseSearchCriteria? criteria = null;
        _repository
            .Setup(r => r.SearchAsync(It.IsAny<ExpenseSearchCriteria>(), It.IsAny<CancellationToken>()))
            .Callback<ExpenseSearchCriteria, CancellationToken>((c, _) => criteria = c)
            .ReturnsAsync(new PagedResult<Expense>([], 2, 50, 0));

        await CreateService().SearchAsync(
            new ExpenseListQuery(Status: ExpenseStatus.Pending, Category: ExpenseCategory.Travel, Page: 2, PageSize: 50),
            CancellationToken.None);

        Assert.Null(criteria!.OnlyRequesterId);
        Assert.Equal(_userId, criteria.ViewerId);
        Assert.Equal(ExpenseStatus.Pending, criteria.Status);
        Assert.Equal(ExpenseCategory.Travel, criteria.Category);
        Assert.Equal(new PageRequest(2, 50), criteria.Page);
    }

    private Expense StoredPendingOf(Guid requesterId)
    {
        var expense = DraftOf(requesterId);
        expense.Submit(requesterId, 34m, Now.UtcDateTime);
        Stored(expense);
        return expense;
    }

    [Fact]
    public async Task Personnel_cannot_see_someone_elses_expense()
    {
        var othersPending = StoredPendingOf(Guid.NewGuid());

        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().GetAsync(othersPending.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Hr_sees_someone_elses_submitted_expense()
    {
        ActAs("HR");
        var othersPending = StoredPendingOf(Guid.NewGuid());

        var visible = await CreateService().GetAsync(othersPending.Id, CancellationToken.None);

        Assert.Equal(othersPending.Id, visible.Id);
    }

    [Theory]
    [InlineData("HR")]
    [InlineData("Admin")]
    public async Task Hr_and_admin_see_someone_elses_draft(string role)
    {
        ActAs(role);
        var othersDraft = DraftOf(Guid.NewGuid());
        Stored(othersDraft);

        var visible = await CreateService().GetAsync(othersDraft.Id, CancellationToken.None);

        Assert.Equal(othersDraft.Id, visible.Id);
        Assert.Equal(ExpenseStatus.Draft, visible.Status);
    }

    [Fact]
    public async Task Personnel_cannot_see_someone_elses_draft()
    {
        var othersDraft = DraftOf(Guid.NewGuid());
        Stored(othersDraft);

        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().GetAsync(othersDraft.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Missing_expense_throws_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().GetAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Submit_of_an_already_submitted_expense_does_not_fetch_a_rate()
    {
        var pending = StoredPendingOf(_userId);

        await Assert.ThrowsAsync<BuildingBlocks.Domain.DomainException>(() => CreateService().SubmitAsync(pending.Id, CancellationToken.None));

        _rates.Verify(r => r.GetRateToTryAsync(It.IsAny<Currency>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_without_name_claim_is_forbidden()
    {
        _user.Setup(u => u.Name).Returns((string?)null);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            CreateService().CreateAsync(new CreateExpenseRequest(ExpenseCategory.Travel, 100m, Currency.TRY, ValidDescription), CancellationToken.None));

        _repository.Verify(r => r.AddAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Missing_user_is_forbidden()
    {
        _user.Setup(u => u.UserId).Returns((Guid?)null);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            CreateService().CreateAsync(new CreateExpenseRequest(ExpenseCategory.Travel, 100m, Currency.TRY, ValidDescription), CancellationToken.None));
    }

    [Fact]
    public async Task Internal_get_is_forbidden_for_users()
    {
        var expense = DraftOf(Guid.NewGuid());
        _repository.Setup(r => r.GetByIdAsync(expense.Id, It.IsAny<CancellationToken>())).ReturnsAsync(expense);

        await Assert.ThrowsAsync<ForbiddenException>(() => CreateService().GetInternalAsync(expense.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Internal_get_returns_expense_to_service_callers()
    {
        var expense = DraftOf(Guid.NewGuid());
        _repository.Setup(r => r.GetByIdAsync(expense.Id, It.IsAny<CancellationToken>())).ReturnsAsync(expense);
        _user.Setup(u => u.IsService).Returns(true);

        var result = await CreateService().GetInternalAsync(expense.Id, CancellationToken.None);

        Assert.Equal(expense.RequesterId, result.RequesterId);
    }
}
