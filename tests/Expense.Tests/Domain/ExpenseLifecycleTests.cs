namespace Expense.Tests.Domain;

using BuildingBlocks.Domain;
using Expense.Domain.Expenses;
using Expense.Domain.Expenses.Events;

public class ExpenseLifecycleTests
{
    private static readonly DateTime Now = new(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Requester = Guid.NewGuid();
    private const string ValidDescription = "Ankara customer visit train tickets";

    private static Expense NewDraft() =>
        Expense.Create(Requester, "Ayse Yilmaz", ExpenseCategory.Travel, new Money(1200m, Currency.TRY), ValidDescription);

    [Fact]
    public void Create_starts_as_draft()
    {
        var expense = NewDraft();

        Assert.Equal(ExpenseStatus.Draft, expense.Status);
        Assert.Equal(ApprovalStage.None, expense.Stage);
        Assert.Equal(Requester, expense.RequesterId);
        Assert.Equal("Ayse Yilmaz", expense.RequesterName);
        Assert.Null(expense.AmountInTry);
        Assert.Empty(expense.History);
        Assert.Empty(expense.DomainEvents);
    }

    [Fact]
    public void Description_of_19_chars_is_rejected()
    {
        var ex = Assert.Throws<DomainException>(() =>
            Expense.Create(Requester, "Ayse", ExpenseCategory.Other, new Money(10m, Currency.TRY), new string('a', 19)));

        Assert.Equal(ExpenseErrors.DescriptionTooShort, ex.Code);
    }

    [Fact]
    public void Description_of_20_chars_is_accepted()
    {
        var twenty = new string('a', 20);

        var expense = Expense.Create(Requester, "Ayse", ExpenseCategory.Other, new Money(10m, Currency.TRY), twenty);

        Assert.Equal(twenty, expense.Description);
    }

    [Fact]
    public void Description_is_checked_after_trimming()
    {
        var padded = "   " + new string('a', 19) + "   ";

        var ex = Assert.Throws<DomainException>(() =>
            Expense.Create(Requester, "Ayse", ExpenseCategory.Other, new Money(10m, Currency.TRY), padded));

        Assert.Equal(ExpenseErrors.DescriptionTooShort, ex.Code);
    }

    [Fact]
    public void Submit_moves_draft_to_pending_awaiting_hr_and_raises_event()
    {
        var expense = NewDraft();

        expense.Submit(Requester, 1m, Now);

        Assert.Equal(ExpenseStatus.Pending, expense.Status);
        Assert.Equal(ApprovalStage.AwaitingHr, expense.Stage);
        Assert.Equal(1200m, expense.AmountInTry);
        Assert.Equal(1m, expense.ExchangeRate);
        Assert.Equal(Now, expense.SubmittedAt);
        var submitted = Assert.IsType<ExpenseSubmittedDomainEvent>(Assert.Single(expense.DomainEvents));
        Assert.Equal(expense.Id, submitted.ExpenseId);
        Assert.Equal(Now, submitted.OccurredAtUtc);
    }

    [Fact]
    public void Requester_name_is_required()
    {
        Assert.Throws<ArgumentException>(() =>
            Expense.Create(Requester, " ", ExpenseCategory.Other, new Money(10m, Currency.TRY), ValidDescription));
    }

    [Fact]
    public void Submit_preconditions_can_be_checked_before_the_rate_is_known()
    {
        var expense = NewDraft();

        var ex = Assert.Throws<DomainException>(() => expense.EnsureCanSubmit(Guid.NewGuid()));

        Assert.Equal(ExpenseErrors.NotOwner, ex.Code);
    }

    [Fact]
    public void Submit_twice_is_invalid_transition()
    {
        var expense = NewDraft();
        expense.Submit(Requester, 1m, Now);

        var ex = Assert.Throws<DomainException>(() => expense.Submit(Requester, 1m, Now));

        Assert.Equal(ExpenseErrors.InvalidStatusTransition, ex.Code);
    }

    [Fact]
    public void Only_owner_can_update()
    {
        var expense = NewDraft();

        var ex = Assert.Throws<DomainException>(() =>
            expense.Update(Guid.NewGuid(), ExpenseCategory.Training, new Money(50m, Currency.EUR), ValidDescription));

        Assert.Equal(ExpenseErrors.NotOwner, ex.Code);
    }

    [Fact]
    public void Only_owner_can_submit()
    {
        var expense = NewDraft();

        var ex = Assert.Throws<DomainException>(() => expense.Submit(Guid.NewGuid(), 1m, Now));

        Assert.Equal(ExpenseErrors.NotOwner, ex.Code);
    }

    [Fact]
    public void Only_owner_can_delete()
    {
        var expense = NewDraft();

        var ex = Assert.Throws<DomainException>(() => expense.Delete(Guid.NewGuid(), Now));

        Assert.Equal(ExpenseErrors.NotOwner, ex.Code);
    }

    [Fact]
    public void Owner_can_update_draft()
    {
        var expense = NewDraft();

        expense.Update(Requester, ExpenseCategory.Training, new Money(99.90m, Currency.EUR), "Online architecture course fee");

        Assert.Equal(ExpenseCategory.Training, expense.Category);
        Assert.Equal(new Money(99.90m, Currency.EUR), expense.Amount);
        Assert.Equal("Online architecture course fee", expense.Description);
    }

    [Fact]
    public void Update_after_submit_is_rejected()
    {
        var expense = NewDraft();
        expense.Submit(Requester, 1m, Now);

        var ex = Assert.Throws<DomainException>(() =>
            expense.Update(Requester, ExpenseCategory.Other, new Money(10m, Currency.TRY), ValidDescription));

        Assert.Equal(ExpenseErrors.InvalidStatusTransition, ex.Code);
    }

    [Fact]
    public void Deleting_a_draft_marks_it_deleted()
    {
        var draft = NewDraft();

        draft.Delete(Requester, Now);

        Assert.True(draft.IsDeleted);
        Assert.Equal(Requester, draft.DeletedBy);
        Assert.Equal(Now, draft.DeletedAt);
    }

    [Fact]
    public void Submitted_expense_cannot_be_deleted()
    {
        var submitted = NewDraft();
        submitted.Submit(Requester, 1m, Now);

        var ex = Assert.Throws<DomainException>(() => submitted.Delete(Requester, Now));

        Assert.Equal(ExpenseErrors.InvalidStatusTransition, ex.Code);
        Assert.False(submitted.IsDeleted);
    }
}
