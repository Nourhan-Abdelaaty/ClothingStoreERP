using ClothingStoreERP.Domain.Expenses;

namespace ClothingStoreERP.UnitTests.Expenses;

public sealed class ExpenseDomainTests
{
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithValidInput_CreatesPostedExpenseWithNormalizedText()
    {
        var id = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var expenseNumber = Expense.GenerateExpenseNumber(id, NowUtc);

        var expense = Expense.Create(
            id,
            expenseNumber,
            new DateOnly(2026, 12, 27),
            accountId,
            1500.55m,
            ExpensePaymentMethod.Cash,
            "  Store rent  ",
            NowUtc,
            "user-1",
            payee: "  Landlord  ",
            referenceNumber: "  REC-001  ",
            notes: "  Monthly payment  ");

        Assert.Equal(id, expense.Id);
        Assert.Equal(expenseNumber, expense.ExpenseNumber);
        Assert.StartsWith("EXP-20261227-", expense.ExpenseNumber, StringComparison.Ordinal);
        Assert.Equal(ExpenseStatus.Posted, expense.Status);
        Assert.Equal(Expense.DefaultCurrency, expense.Currency);
        Assert.Equal(1500.55m, expense.Amount);
        Assert.Equal("Store rent", expense.Description);
        Assert.Equal("Landlord", expense.Payee);
        Assert.Equal("REC-001", expense.ReferenceNumber);
        Assert.Equal("Monthly payment", expense.Notes);
        Assert.Null(expense.JournalEntryId);
        Assert.Null(expense.ReversalJournalEntryId);
    }

    [Fact]
    public void Create_WithMoreThanTwoDecimalPlaces_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            Expense.Create(
                Guid.NewGuid(),
                "EXP-20261227-12345678",
                new DateOnly(2026, 12, 27),
                Guid.NewGuid(),
                100.123m,
                ExpensePaymentMethod.Cash,
                "Electricity bill",
                NowUtc,
                "user-1"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    public void Create_WithNonPositiveAmount_Throws(decimal amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Expense.Create(
                Guid.NewGuid(),
                "EXP-20261227-12345678",
                new DateOnly(2026, 12, 27),
                Guid.NewGuid(),
                amount,
                ExpensePaymentMethod.Cash,
                "Electricity bill",
                NowUtc,
                "user-1"));
    }

    [Fact]
    public void AttachJournalEntry_OnlyAllowedOnce()
    {
        var expense = CreateSample();
        var jeId = Guid.NewGuid();

        expense.AttachJournalEntry(jeId);
        Assert.Equal(jeId, expense.JournalEntryId);

        Assert.Throws<InvalidOperationException>(() => expense.AttachJournalEntry(Guid.NewGuid()));
    }

    [Fact]
    public void Void_MarksExpenseVoidedAndPreventsDoubleVoid()
    {
        var expense = CreateSample();
        var revId = Guid.NewGuid();

        expense.Void("  Duplicate entry  ", NowUtc.AddHours(1), "admin-1", revId);

        Assert.Equal(ExpenseStatus.Voided, expense.Status);
        Assert.Equal("Duplicate entry", expense.VoidReason);
        Assert.Equal("admin-1", expense.VoidedByUserId);
        Assert.Equal(revId, expense.ReversalJournalEntryId);
        Assert.NotNull(expense.VoidedAtUtc);

        Assert.Throws<InvalidOperationException>(() =>
            expense.Void("Second reason", NowUtc.AddHours(2), "admin-1"));
    }

    private static Expense CreateSample() =>
        Expense.Create(
            Guid.NewGuid(),
            "EXP-20261227-ABCDEF12",
            new DateOnly(2026, 12, 27),
            Guid.NewGuid(),
            250m,
            ExpensePaymentMethod.VodafoneCash,
            "Delivery courier",
            NowUtc,
            "user-1");
}
