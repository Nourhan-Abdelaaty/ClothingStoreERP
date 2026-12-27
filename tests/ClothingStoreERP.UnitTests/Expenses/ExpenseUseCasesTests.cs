using ClothingStoreERP.Application.Expenses;
using ClothingStoreERP.Domain.Expenses;

namespace ClothingStoreERP.UnitTests.Expenses;

public sealed class ExpenseUseCasesTests
{
    [Fact]
    public async Task CreateAsync_RejectsInvalidInputs()
    {
        var store = new FakeExpenseStore();
        var useCases = new ExpenseUseCases(store);

        var result = await useCases.CreateAsync(
            new CreateExpenseInput(
                ExpenseDate: default,
                ExpenseAccountId: Guid.Empty,
                Amount: -10m,
                PaymentMethod: (ExpensePaymentMethod)99,
                Description: "   "),
            performedByUserId: "");

        Assert.False(result.Succeeded);
        Assert.Equal(ExpenseOutcome.ValidationFailed, result.Outcome);
        Assert.NotNull(result.Errors);
        Assert.Contains(result.Errors!, e => e.Code == "UserIdRequired");
        Assert.Contains(result.Errors!, e => e.Code == "InvalidDate");
        Assert.Contains(result.Errors!, e => e.Code == "ExpenseCategoryRequired");
        Assert.Contains(result.Errors!, e => e.Code == "InvalidAmount");
        Assert.Contains(result.Errors!, e => e.Code == "InvalidPaymentMethod");
        Assert.Contains(result.Errors!, e => e.Code == "DescriptionRequired");
        Assert.Null(store.LastCreateInput);
    }

    [Fact]
    public async Task CreateAsync_NormalizesAndForwardsValidInput()
    {
        var store = new FakeExpenseStore();
        var useCases = new ExpenseUseCases(store);
        var accountId = Guid.NewGuid();

        var result = await useCases.CreateAsync(
            new CreateExpenseInput(
                ExpenseDate: new DateOnly(2026, 12, 27),
                ExpenseAccountId: accountId,
                Amount: 450.5m,
                PaymentMethod: ExpensePaymentMethod.BankTransfer,
                Description: "  Internet bill  ",
                Payee: "  ISP  ",
                ReferenceNumber: "  INV-77  ",
                Notes: "  December  "),
            performedByUserId: "  user-1  ");

        Assert.True(result.Succeeded);
        Assert.NotNull(store.LastCreateInput);
        Assert.Equal("Internet bill", store.LastCreateInput!.Description);
        Assert.Equal("ISP", store.LastCreateInput.Payee);
        Assert.Equal("INV-77", store.LastCreateInput.ReferenceNumber);
        Assert.Equal("December", store.LastCreateInput.Notes);
        Assert.Equal("user-1", store.LastUserId);
    }

    [Fact]
    public async Task VoidAsync_RequiresReasonAndValidId()
    {
        var store = new FakeExpenseStore();
        var useCases = new ExpenseUseCases(store);

        var result = await useCases.VoidAsync(new VoidExpenseInput(Guid.Empty, "   "), "admin-1");

        Assert.False(result.Succeeded);
        Assert.Equal(ExpenseOutcome.ValidationFailed, result.Outcome);
        Assert.Contains(result.Errors!, e => e.Code == "ExpenseNotFound");
        Assert.Contains(result.Errors!, e => e.Code == "VoidReasonRequired");
    }

    [Fact]
    public async Task SearchAsync_NormalizesDateRangeAndPagination()
    {
        var store = new FakeExpenseStore();
        var useCases = new ExpenseUseCases(store);

        await useCases.SearchAsync(new ExpenseSearchCriteria(
            SearchTerm: "  rent  ",
            FromDate: new DateOnly(2026, 12, 31),
            ToDate: new DateOnly(2026, 12, 1),
            PageNumber: 0,
            PageSize: 500));

        Assert.NotNull(store.LastSearchCriteria);
        Assert.Equal("rent", store.LastSearchCriteria!.SearchTerm);
        Assert.Equal(new DateOnly(2026, 12, 1), store.LastSearchCriteria.FromDate);
        Assert.Equal(new DateOnly(2026, 12, 31), store.LastSearchCriteria.ToDate);
        Assert.Equal(1, store.LastSearchCriteria.PageNumber);
        Assert.Equal(ExpenseConstants.MaxPageSize, store.LastSearchCriteria.PageSize);
    }

    private sealed class FakeExpenseStore : IExpenseStore
    {
        public CreateExpenseInput? LastCreateInput { get; private set; }
        public string? LastUserId { get; private set; }
        public ExpenseSearchCriteria? LastSearchCriteria { get; private set; }

        public Task<ExpenseResult<IReadOnlyList<ExpenseCategoryOptionDto>>> GetCategoriesAsync(
            bool includeInactive = false,
            CancellationToken cancellationToken = default)
            => Task.FromResult(ExpenseResult<IReadOnlyList<ExpenseCategoryOptionDto>>.Success([]));

        public Task<ExpenseResult<ExpenseSearchResult>> SearchAsync(
            ExpenseSearchCriteria criteria,
            CancellationToken cancellationToken = default)
        {
            LastSearchCriteria = criteria;
            return Task.FromResult(ExpenseResult<ExpenseSearchResult>.Success(
                new ExpenseSearchResult([], 0, criteria.PageNumber, criteria.PageSize, 0m, 0, 0, [])));
        }

        public Task<ExpenseResult<ExpenseDetailsDto>> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
            => Task.FromResult(ExpenseResult<ExpenseDetailsDto>.Failure(ExpenseOutcome.NotFound, "ExpenseNotFound"));

        public Task<ExpenseResult<Guid>> CreateAsync(
            CreateExpenseInput input,
            string performedByUserId,
            CancellationToken cancellationToken = default)
        {
            LastCreateInput = input;
            LastUserId = performedByUserId;
            return Task.FromResult(ExpenseResult<Guid>.Success(Guid.NewGuid()));
        }

        public Task<ExpenseResult> VoidAsync(
            VoidExpenseInput input,
            string performedByUserId,
            CancellationToken cancellationToken = default)
            => Task.FromResult(ExpenseResult.Success());
    }
}
