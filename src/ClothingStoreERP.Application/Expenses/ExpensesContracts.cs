using ClothingStoreERP.Domain.Expenses;

namespace ClothingStoreERP.Application.Expenses;

public static class ExpenseConstants
{
    public const string OperatingExpensesGroupCode = "5300";
    public const string SourceModule = "Expenses";
    public const string SourceDocumentType = "Expense";
    public const string PostingKey = "EXPENSE_POST";
    public const string CurrencyCode = Expense.DefaultCurrency;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
}

public enum ExpenseOutcome
{
    Succeeded,
    ValidationFailed,
    NotFound,
    Conflict,
    PeriodClosed,
    BeforeCutoverDate,
    AccountInvalid,
    AccountMappingMissing,
    Failure,
    Cancelled
}

public sealed record ExpenseError(
    string Code,
    string? Field = null,
    string? Message = null);

public sealed record ExpenseResult(
    ExpenseOutcome Outcome,
    IReadOnlyList<ExpenseError>? Errors = null)
{
    public bool Succeeded => Outcome == ExpenseOutcome.Succeeded;

    public static ExpenseResult Success() => new(ExpenseOutcome.Succeeded);

    public static ExpenseResult Validation(params ExpenseError[] errors) =>
        new(ExpenseOutcome.ValidationFailed, errors);

    public static ExpenseResult Failure(ExpenseOutcome outcome, string code, string? field = null, string? message = null) =>
        new(outcome, [new ExpenseError(code, field, message)]);

    public static ExpenseResult Cancelled() => new(ExpenseOutcome.Cancelled);
}

public sealed record ExpenseResult<T>(
    ExpenseOutcome Outcome,
    T? Value = default,
    IReadOnlyList<ExpenseError>? Errors = null)
{
    public bool Succeeded => Outcome == ExpenseOutcome.Succeeded;

    public static ExpenseResult<T> Success(T value) =>
        new(ExpenseOutcome.Succeeded, value);

    public static ExpenseResult<T> Validation(params ExpenseError[] errors) =>
        new(ExpenseOutcome.ValidationFailed, default, errors);

    public static ExpenseResult<T> Failure(ExpenseOutcome outcome, string code, string? field = null, string? message = null) =>
        new(outcome, default, [new ExpenseError(code, field, message)]);

    public static ExpenseResult<T> Cancelled() =>
        new(ExpenseOutcome.Cancelled);
}

public sealed record ExpenseCategoryOptionDto(
    Guid Id,
    string Code,
    string NameEn,
    string NameAr,
    bool IsActive);

public sealed record CreateExpenseInput(
    DateOnly ExpenseDate,
    Guid ExpenseAccountId,
    decimal Amount,
    ExpensePaymentMethod PaymentMethod,
    string Description,
    string? Payee = null,
    string? ReferenceNumber = null,
    string? Notes = null);

public sealed record VoidExpenseInput(
    Guid ExpenseId,
    string Reason);

public sealed record ExpenseSearchCriteria(
    string? SearchTerm = null,
    Guid? ExpenseAccountId = null,
    ExpensePaymentMethod? PaymentMethod = null,
    ExpenseStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int PageNumber = 1,
    int PageSize = ExpenseConstants.DefaultPageSize);

public sealed record ExpenseListItemDto(
    Guid Id,
    string ExpenseNumber,
    DateOnly ExpenseDate,
    Guid ExpenseAccountId,
    string AccountCode,
    string AccountNameEn,
    string AccountNameAr,
    decimal Amount,
    ExpensePaymentMethod PaymentMethod,
    ExpenseStatus Status,
    string? Payee,
    string Description,
    string? ReferenceNumber,
    Guid? JournalEntryId,
    string? JournalEntryNumber,
    string? VoidReason,
    DateTimeOffset CreatedAtUtc);

public sealed record ExpenseCategoryBreakdownDto(
    Guid AccountId,
    string AccountCode,
    string AccountNameEn,
    string AccountNameAr,
    decimal TotalAmount,
    int Count);

public sealed record ExpenseSearchResult(
    IReadOnlyList<ExpenseListItemDto> Items,
    int TotalCount,
    int PageNumber,
    int PageSize,
    decimal TotalPostedAmount,
    int PostedCount,
    int VoidedCount,
    IReadOnlyList<ExpenseCategoryBreakdownDto> CategoryBreakdown);

public sealed record ExpenseDetailsDto(
    Guid Id,
    string ExpenseNumber,
    DateOnly ExpenseDate,
    Guid ExpenseAccountId,
    string AccountCode,
    string AccountNameEn,
    string AccountNameAr,
    decimal Amount,
    string Currency,
    ExpensePaymentMethod PaymentMethod,
    ExpenseStatus Status,
    string? Payee,
    string Description,
    string? ReferenceNumber,
    string? Notes,
    Guid? JournalEntryId,
    string? JournalEntryNumber,
    Guid? ReversalJournalEntryId,
    string? ReversalJournalEntryNumber,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserName,
    DateTimeOffset? VoidedAtUtc,
    string? VoidedByUserName,
    string? VoidReason);

public interface IExpenseStore
{
    Task<ExpenseResult<IReadOnlyList<ExpenseCategoryOptionDto>>> GetCategoriesAsync(
        bool includeInactive = false,
        CancellationToken cancellationToken = default);

    Task<ExpenseResult<ExpenseSearchResult>> SearchAsync(
        ExpenseSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<ExpenseResult<ExpenseDetailsDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<ExpenseResult<Guid>> CreateAsync(
        CreateExpenseInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<ExpenseResult> VoidAsync(
        VoidExpenseInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);
}

public interface IExpenseUseCases
{
    Task<ExpenseResult<IReadOnlyList<ExpenseCategoryOptionDto>>> GetCategoriesAsync(
        bool includeInactive = false,
        CancellationToken cancellationToken = default);

    Task<ExpenseResult<ExpenseSearchResult>> SearchAsync(
        ExpenseSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<ExpenseResult<ExpenseDetailsDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<ExpenseResult<Guid>> CreateAsync(
        CreateExpenseInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<ExpenseResult> VoidAsync(
        VoidExpenseInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);
}
