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
    public async Task Create_validates_and_saves_through_unit_of_work()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.CreateAsync(new CreateExpenseRequest(ExpenseCategory.Travel, 100m, Currency.TRY, "too short"), CancellationToken.None));
        _repository.Verify(r => r.AddAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()), Times.Never);

        var result = await service.CreateAsync(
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

    [Fact]
    public async Task Get_of_invisible_expense_throws_not_found()
    {
        var othersPending = DraftOf(Guid.NewGuid());
        othersPending.Submit(othersPending.RequesterId, 34m, Now.UtcDateTime);
        var othersDraft = DraftOf(Guid.NewGuid());
        Stored(othersPending);
        Stored(othersDraft);

        // Personnel cannot see anyone else's expense.
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().GetAsync(othersPending.Id, CancellationToken.None));

        // HR sees submitted expenses but not other people's drafts.
        ActAs("HR");
        var visible = await CreateService().GetAsync(othersPending.Id, CancellationToken.None);
        Assert.Equal(othersPending.Id, visible.Id);
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().GetAsync(othersDraft.Id, CancellationToken.None));

        // Missing record looks the same.
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().GetAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Missing_user_is_forbidden()
    {
        _user.Setup(u => u.UserId).Returns((Guid?)null);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            CreateService().CreateAsync(new CreateExpenseRequest(ExpenseCategory.Travel, 100m, Currency.TRY, ValidDescription), CancellationToken.None));
    }

    [Fact]
    public async Task Internal_get_is_only_for_service_callers()
    {
        var expense = DraftOf(Guid.NewGuid());
        _repository.Setup(r => r.GetByIdAsync(expense.Id, It.IsAny<CancellationToken>())).ReturnsAsync(expense);

        await Assert.ThrowsAsync<ForbiddenException>(() => CreateService().GetInternalAsync(expense.Id, CancellationToken.None));

        _user.Setup(u => u.IsService).Returns(true);
        var result = await CreateService().GetInternalAsync(expense.Id, CancellationToken.None);
        Assert.Equal(expense.RequesterId, result.RequesterId);
    }
}
