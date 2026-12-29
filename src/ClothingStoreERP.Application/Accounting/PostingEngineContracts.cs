using ClothingStoreERP.Domain.Accounting;

namespace ClothingStoreERP.Application.Accounting;

/// <summary>
/// Stable logical account mapping keys resolved via AccountMappings at posting time.
/// Business modules reference these keys rather than hardcoding GL account codes.
/// </summary>
public static class AccountingMappingKeys
{
    public const string CashOnHand = "CASH_ON_HAND";
    public const string BankTransfer = "BANK_TRANSFER";
    public const string VodafoneCash = "VODAFONE_CASH";
    public const string AccountsReceivable = "ACCOUNTS_RECEIVABLE";
    public const string Inventory = "INVENTORY";
    public const string SupplierCreditReceivable = "SUPPLIER_CREDIT_RECEIVABLE";
    public const string AccountsPayable = "ACCOUNTS_PAYABLE";
    public const string CustomerCreditLiability = "CUSTOMER_CREDIT_LIABILITY";
    public const string OwnersCapital = "OWNERS_CAPITAL";
    public const string RetainedEarnings = "RETAINED_EARNINGS";
    public const string OpeningBalanceEquity = "OPENING_BALANCE_EQUITY";
    public const string SalesRevenue = "SALES_REVENUE";
    public const string SalesReturns = "SALES_RETURNS";
    public const string SalesDiscounts = "SALES_DISCOUNTS";
    public const string Cogs = "COGS";
    public const string PurchaseDiscounts = "PURCHASE_DISCOUNTS";
    public const string InventoryAdjustment = "INVENTORY_ADJUSTMENT";
    public const string InventoryShortage = "INVENTORY_SHORTAGE";
    public const string InventorySurplus = "INVENTORY_SURPLUS";
}

public enum PostingOutcome
{
    Succeeded,
    ValidationFailed,
    PeriodClosed,
    BeforeCutoverDate,
    DuplicatePosting,
    AccountMappingMissing,
    AccountInactiveOrNonPostable,
    AlreadyReversed,
    NotFound,
    Conflict,
    Failure,
    Cancelled
}

public sealed record PostingError(
    string Code,
    string? Field = null,
    string? Message = null);

public sealed record PostingResult(
    PostingOutcome Outcome,
    Guid? JournalEntryId = null,
    string? EntryNumber = null,
    IReadOnlyList<PostingError>? Errors = null)
{
    public bool Succeeded => Outcome == PostingOutcome.Succeeded;

    public static PostingResult Success(Guid journalEntryId, string entryNumber) =>
        new(PostingOutcome.Succeeded, journalEntryId, entryNumber);

    public static PostingResult Validation(params PostingError[] errors) =>
        new(PostingOutcome.ValidationFailed, Errors: errors);

    public static PostingResult Failure(PostingOutcome outcome, string code, string? field = null, string? message = null) =>
        new(outcome, Errors: [new PostingError(code, field, message)]);

    public static PostingResult Cancelled() =>
        new(PostingOutcome.Cancelled);
}

/// <summary>
/// A single posting line referencing either an explicit AccountId or a logical MappingKey.
/// </summary>
public sealed record JournalPostingLineRequest(
    Guid? AccountId,
    string? MappingKey,
    decimal Debit,
    decimal Credit,
    string? Description = null,
    Guid? CustomerId = null,
    Guid? SupplierId = null,
    decimal? TaxAmount = null,
    string? TaxCode = null);

public sealed record JournalPostingRequest(
    DateOnly EntryDate,
    JournalEntryType EntryType,
    string Description,
    string SourceModule,
    string SourceDocumentType,
    Guid? SourceDocumentId,
    string? SourceDocumentNumber,
    string PostingKey,
    DateTimeOffset PostedAtUtc,
    string PerformedByUserId,
    IReadOnlyList<JournalPostingLineRequest> Lines,
    Guid? ReferenceJournalEntryId = null,
    DiscountPostingRole DiscountPostingRole = DiscountPostingRole.None,
    string? Notes = null);

public sealed record JournalReversalRequest(
    Guid OriginalJournalEntryId,
    DateOnly ReversalDate,
    string ReversalReason,
    DateTimeOffset PostedAtUtc,
    string PerformedByUserId,
    string? Notes = null,
    bool AllowSystemEntryReversal = true);

/// <summary>
/// Centralized Accounting Posting Engine contract.
/// Business modules must post all GL entries through this contract inside their active database transaction.
/// </summary>
public interface IAccountingPostingEngine
{
    Task<PostingResult> PostAsync(
        JournalPostingRequest request,
        CancellationToken cancellationToken = default);

    Task<PostingResult> ReverseAsync(
        JournalReversalRequest request,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<Guid>> ResolveAccountIdAsync(
        string mappingKey,
        CancellationToken cancellationToken = default);
}
