using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.Application.Sales;

public static class SalesDefaults
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const string CurrencyCode = SalesInvoice.DefaultCurrency;
    public const string DuplicateSkuMessage = SalesInvoice.DuplicateSkuErrorMessage;
}

public enum SalesOutcome
{
    Succeeded,
    ValidationFailed,
    InsufficientStock,
    CreditLimitExceeded,
    InsufficientCustomerCredit,
    Conflict,
    NotFound,
    Failure,
    Cancelled
}

public enum SalesInvoicePaymentState
{
    Unpaid = 0,
    PartiallyPaid = 1,
    Paid = 2
}

public enum CustomerStatementEntryType
{
    SalesInvoice = 1,
    CustomerPayment = 2,
    SalesReturn = 3,
    CustomerCreditIssued = 4,
    CustomerCreditUsed = 5,
    CustomerCreditVoidReversal = 6,
    ExchangeOffset = 7
}

public sealed record SalesError(
    string Code,
    string? Field = null,
    string? Message = null,
    string? Sku = null,
    decimal? RequestedQuantity = null,
    decimal? AvailableQuantity = null,
    decimal? RemainingBalance = null,
    decimal? AvailableCredit = null);

public sealed record SalesResult(SalesOutcome Outcome, IReadOnlyList<SalesError>? Errors = null)
{
    public static SalesResult Success() => new(SalesOutcome.Succeeded);

    public static SalesResult Validation(params SalesError[] errors) =>
        new(SalesOutcome.ValidationFailed, errors);

    public static SalesResult InsufficientStock(
        string sku,
        decimal requestedQuantity,
        decimal availableQuantity,
        string? field = null,
        string? message = null) =>
        new(
            SalesOutcome.InsufficientStock,
            [new SalesError(
                "InsufficientStock",
                field,
                message ?? $"Insufficient stock for SKU '{sku}'. Requested: {requestedQuantity}, available: {availableQuantity}.",
                sku,
                requestedQuantity,
                availableQuantity)]);

    public static SalesResult CreditLimitExceeded(
        decimal requestedUnpaid,
        decimal availableCredit,
        string? field = null,
        string? message = null) =>
        new(
            SalesOutcome.CreditLimitExceeded,
            [new SalesError(
                "CreditLimitExceeded",
                field,
                message ?? $"Credit limit exceeded. Requested unpaid: {requestedUnpaid}, available credit: {availableCredit}.",
                AvailableCredit: availableCredit)]);

    public static SalesResult InsufficientCustomerCredit(
        decimal requestedAmount,
        decimal availableCreditBalance,
        string? field = null,
        string? message = null) =>
        new(
            SalesOutcome.InsufficientCustomerCredit,
            [new SalesError(
                "InsufficientCustomerCredit",
                field,
                message ?? $"Insufficient customer credit balance. Requested: {requestedAmount}, available: {availableCreditBalance}.",
                AvailableCredit: availableCreditBalance)]);

    public static SalesResult Conflict(string code, string? field = null, string? message = null) =>
        new(SalesOutcome.Conflict, [new SalesError(code, field, message)]);

    public static SalesResult NotFound(string code, string? field = null, string? message = null) =>
        new(SalesOutcome.NotFound, [new SalesError(code, field, message)]);

    public static SalesResult Failure(string code, string? message = null) =>
        new(SalesOutcome.Failure, [new SalesError(code, null, message)]);

    public static SalesResult Cancelled() => new(SalesOutcome.Cancelled);
}

public sealed record SalesResult<T>(
    SalesOutcome Outcome,
    T? Value = default,
    IReadOnlyList<SalesError>? Errors = null)
{
    public static SalesResult<T> Success(T value) => new(SalesOutcome.Succeeded, value);

    public static SalesResult<T> Validation(params SalesError[] errors) =>
        new(SalesOutcome.ValidationFailed, default, errors);

    public static SalesResult<T> InsufficientStock(
        string sku,
        decimal requestedQuantity,
        decimal availableQuantity,
        string? field = null,
        string? message = null) =>
        new(
            SalesOutcome.InsufficientStock,
            default,
            [new SalesError(
                "InsufficientStock",
                field,
                message ?? $"Insufficient stock for SKU '{sku}'. Requested: {requestedQuantity}, available: {availableQuantity}.",
                sku,
                requestedQuantity,
                availableQuantity)]);

    public static SalesResult<T> CreditLimitExceeded(
        decimal requestedUnpaid,
        decimal availableCredit,
        string? field = null,
        string? message = null) =>
        new(
            SalesOutcome.CreditLimitExceeded,
            default,
            [new SalesError(
                "CreditLimitExceeded",
                field,
                message ?? $"Credit limit exceeded. Requested unpaid: {requestedUnpaid}, available credit: {availableCredit}.",
                AvailableCredit: availableCredit)]);

    public static SalesResult<T> InsufficientCustomerCredit(
        decimal requestedAmount,
        decimal availableCreditBalance,
        string? field = null,
        string? message = null) =>
        new(
            SalesOutcome.InsufficientCustomerCredit,
            default,
            [new SalesError(
                "InsufficientCustomerCredit",
                field,
                message ?? $"Insufficient customer credit balance. Requested: {requestedAmount}, available: {availableCreditBalance}.",
                AvailableCredit: availableCreditBalance)]);

    public static SalesResult<T> Conflict(string code, string? field = null, string? message = null) =>
        new(SalesOutcome.Conflict, default, [new SalesError(code, field, message)]);

    public static SalesResult<T> NotFound(string code, string? field = null, string? message = null) =>
        new(SalesOutcome.NotFound, default, [new SalesError(code, field, message)]);

    public static SalesResult<T> Failure(string code, string? message = null) =>
        new(SalesOutcome.Failure, default, [new SalesError(code, null, message)]);

    public static SalesResult<T> Cancelled() => new(SalesOutcome.Cancelled);
}

// --- Variant Lookup (POS) ---

public sealed record VariantUnitOptionResult(
    Guid UnitOfMeasureId,
    string UnitName,
    string? UnitSymbol,
    bool AllowFractions,
    decimal ConversionFactor,
    decimal SellingPrice,
    string? Barcode,
    bool IsBaseUnit,
    bool IsDefaultSalesUnit,
    bool IsDefaultPurchaseUnit);

public sealed record VariantLookupResult(
    Guid ProductId,
    Guid ProductVariantId,
    string ProductName,
    string Sku,
    string? Barcode,
    string? Size,
    string? Color,
    decimal SellingPrice,
    decimal QuantityOnHand,
    bool IsActive,
    Guid? MatchedUnitOfMeasureId = null,
    string? MatchedUnitName = null,
    decimal MatchedConversionFactor = 1m,
    bool MatchedAllowFractions = true,
    IReadOnlyList<VariantUnitOptionResult>? AvailableUnits = null);

// --- Customer Contracts ---

public sealed record CreateCustomerInput(
    string Name,
    decimal CreditLimit = 0m,
    string? Phone = null,
    string? Email = null,
    string? Address = null,
    string? Notes = null);

public sealed record UpdateCustomerInput(
    Guid CustomerId,
    string Name,
    string? Phone = null,
    string? Email = null,
    string? Address = null,
    string? Notes = null);

public sealed record UpdateCustomerCreditLimitInput(
    Guid CustomerId,
    decimal NewCreditLimit);

public sealed record CustomerSearchCriteria(
    string? Name = null,
    bool? IsActive = null,
    int PageNumber = 1,
    int PageSize = SalesDefaults.DefaultPageSize);

public sealed record CustomerCreditSummary(
    Guid CustomerId,
    decimal CreditLimit,
    decimal CurrentOutstanding,
    decimal AvailableCredit,
    decimal CustomerCreditBalance);

public sealed record CustomerResult(
    Guid Id,
    string Name,
    string? Phone,
    string? Email,
    string? Address,
    string? Notes,
    decimal CreditLimit,
    decimal CurrentOutstanding,
    decimal AvailableCredit,
    decimal CustomerCreditBalance,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId,
    DateTimeOffset? UpdatedAtUtc,
    string? UpdatedByUserId);

// --- Payment Allocation Input ---

public sealed record PaymentMethodAllocationInput(
    SalesPaymentMethod PaymentMethod,
    decimal Amount,
    string? ReferenceNumber = null);

// --- Sales Invoice Contracts ---

public sealed record SalesInvoiceLineInput(
    Guid ProductVariantId,
    decimal Quantity,
    DiscountType LineDiscountType = DiscountType.None,
    decimal LineDiscountValue = 0m,
    decimal? UnitPrice = null,
    Guid? UnitOfMeasureId = null);

public sealed record CreateSalesInvoiceDraftInput(
    Guid? CustomerId,
    SaleType SaleType,
    DateOnly InvoiceDate,
    DiscountType DiscountType,
    decimal DiscountValue,
    IReadOnlyList<SalesInvoiceLineInput> Lines,
    string? Notes = null,
    Guid? WarehouseId = null);

public sealed record UpdateSalesInvoiceDraftInput(
    Guid InvoiceId,
    Guid? CustomerId,
    SaleType SaleType,
    DateOnly InvoiceDate,
    DiscountType DiscountType,
    decimal DiscountValue,
    IReadOnlyList<SalesInvoiceLineInput> Lines,
    string? Notes = null,
    Guid? WarehouseId = null);

public sealed record ApproveSalesInvoiceInput(
    Guid InvoiceId,
    IReadOnlyList<PaymentMethodAllocationInput> InitialPayments,
    string? PaymentNotes = null);

public sealed record CompletePosSaleInput(
    Guid? CustomerId,
    SaleType SaleType,
    DateOnly InvoiceDate,
    DiscountType DiscountType,
    decimal DiscountValue,
    IReadOnlyList<SalesInvoiceLineInput> Lines,
    IReadOnlyList<PaymentMethodAllocationInput> Payments,
    string? Notes = null,
    Guid? WarehouseId = null);

public sealed record SalesInvoiceSearchCriteria(
    string? InvoiceNumber = null,
    string? CustomerName = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    SalesInvoiceStatus? Status = null,
    int PageNumber = 1,
    int PageSize = SalesDefaults.DefaultPageSize,
    Guid? WarehouseId = null);

public sealed record SalesInvoiceLineResult(
    Guid Id,
    Guid ProductId,
    Guid ProductVariantId,
    string SkuSnapshot,
    string ProductNameSnapshot,
    decimal Quantity,
    decimal AlreadyReturnedQuantity,
    decimal ReturnableQuantity,
    decimal UnitPrice,
    decimal GrossLineTotal,
    DiscountType LineDiscountType,
    decimal LineDiscountValue,
    decimal LineDiscountAmount,
    decimal NetLineTotal,
    decimal EffectiveNetLineTotal,
    Guid? UnitOfMeasureId = null,
    string? UnitNameSnapshot = null,
    decimal ConversionFactorSnapshot = 1m,
    decimal BaseQuantity = 0m);

public sealed record SalesInvoiceSummaryResult(
    Guid Id,
    string InvoiceNumber,
    Guid? CustomerId,
    string? CustomerName,
    SaleType SaleType,
    DateOnly InvoiceDate,
    SalesInvoiceStatus Status,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal FinalTotal,
    decimal TotalReturned,
    decimal TotalPaid,
    decimal RemainingBalance,
    SalesInvoicePaymentState PaymentState,
    string Currency,
    int LineCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ApprovedAtUtc,
    Guid? WarehouseId = null,
    string? WarehouseCode = null,
    string? WarehouseName = null);

public sealed record SalesInvoiceDetailResult(
    Guid Id,
    string InvoiceNumber,
    Guid? CustomerId,
    string? CustomerName,
    SaleType SaleType,
    DateOnly InvoiceDate,
    SalesInvoiceStatus Status,
    DiscountType DiscountType,
    decimal DiscountValue,
    decimal Subtotal,
    decimal LineDiscountTotal,
    decimal InvoiceDiscountAmount,
    decimal DiscountAmount,
    decimal FinalTotal,
    decimal TotalReturned,
    decimal TotalPaid,
    decimal TotalCashRefunded,
    decimal NetPayable,
    decimal RemainingBalance,
    decimal RefundablePaidAmount,
    SalesInvoicePaymentState PaymentState,
    string Currency,
    string? Notes,
    Guid? ExchangeForReturnId,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId,
    DateTimeOffset? UpdatedAtUtc,
    string? UpdatedByUserId,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedByUserId,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledByUserId,
    IReadOnlyList<SalesInvoiceLineResult> Lines,
    IReadOnlyList<SalesPaymentResult> Payments,
    IReadOnlyList<SalesReturnSummaryResult> Returns,
    Guid? WarehouseId = null,
    string? WarehouseCode = null,
    string? WarehouseName = null);

// --- Sales Payment Contracts ---

public sealed record RecordSalesPaymentInput(
    Guid SalesInvoiceId,
    DateOnly PaymentDate,
    IReadOnlyList<PaymentMethodAllocationInput> MethodLines,
    string? Notes = null);

public sealed record VoidSalesPaymentInput(
    Guid PaymentId,
    string Reason);

public sealed record SalesPaymentSearchCriteria(
    Guid? SalesInvoiceId = null,
    Guid? CustomerId = null,
    SalesPaymentStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int PageNumber = 1,
    int PageSize = SalesDefaults.DefaultPageSize);

public sealed record SalesPaymentMethodLineResult(
    Guid Id,
    SalesPaymentMethod PaymentMethod,
    decimal Amount,
    string? ReferenceNumber);

public sealed record SalesPaymentResult(
    Guid Id,
    string PaymentNumber,
    Guid SalesInvoiceId,
    string InvoiceNumber,
    Guid? CustomerId,
    string? CustomerName,
    decimal TotalAmount,
    string Currency,
    DateOnly PaymentDate,
    SalesPaymentStatus Status,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId,
    DateTimeOffset? VoidedAtUtc,
    string? VoidedByUserId,
    string? VoidReason,
    IReadOnlyList<SalesPaymentMethodLineResult> MethodLines);

// --- Sales Return & Exchange Contracts ---

public sealed record SalesReturnLineInput(
    Guid SalesInvoiceLineId,
    decimal Quantity,
    string? Notes = null);

public sealed record CreateSalesReturnInput(
    Guid SalesInvoiceId,
    DateOnly ReturnDate,
    SalesReturnType ReturnType,
    string Reason,
    IReadOnlyList<SalesReturnLineInput> Lines,
    decimal CashRefundAmount = 0m,
    decimal CustomerCreditAmount = 0m,
    decimal BalanceReductionAmount = 0m,
    IReadOnlyList<SalesInvoiceLineInput>? ReplacementLines = null,
    DiscountType ReplacementDiscountType = DiscountType.None,
    decimal ReplacementDiscountValue = 0m,
    IReadOnlyList<PaymentMethodAllocationInput>? ReplacementPayments = null,
    string? Notes = null,
    Guid? WarehouseId = null);

public sealed record SalesReturnSearchCriteria(
    Guid? SalesInvoiceId = null,
    Guid? CustomerId = null,
    SalesReturnStatus? Status = null,
    SalesReturnType? ReturnType = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int PageNumber = 1,
    int PageSize = SalesDefaults.DefaultPageSize,
    Guid? WarehouseId = null);

public sealed record SalesReturnLineResult(
    Guid Id,
    Guid SalesInvoiceLineId,
    Guid ProductId,
    Guid ProductVariantId,
    string SkuSnapshot,
    decimal Quantity,
    decimal UnitRefundAmount,
    decimal ReturnAmount,
    string? Notes,
    string? UnitNameSnapshot = null,
    decimal ConversionFactorSnapshot = 1m,
    decimal BaseQuantity = 0m);

public sealed record SalesReturnSummaryResult(
    Guid Id,
    string ReturnNumber,
    Guid SalesInvoiceId,
    string InvoiceNumber,
    Guid? CustomerId,
    string? CustomerName,
    Guid? ExchangeSalesInvoiceId,
    DateOnly ReturnDate,
    SalesReturnType ReturnType,
    SalesReturnStatus Status,
    decimal TotalReturnAmount,
    decimal CashRefundAmount,
    decimal CustomerCreditAmount,
    decimal BalanceReductionAmount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ApprovedAtUtc,
    Guid? WarehouseId = null,
    string? WarehouseCode = null,
    string? WarehouseName = null);

public sealed record SalesReturnDetailResult(
    Guid Id,
    string ReturnNumber,
    Guid SalesInvoiceId,
    string InvoiceNumber,
    Guid? CustomerId,
    string? CustomerName,
    Guid? ExchangeSalesInvoiceId,
    string? ExchangeSalesInvoiceNumber,
    DateOnly ReturnDate,
    SalesReturnType ReturnType,
    SalesReturnStatus Status,
    string Reason,
    string? Notes,
    decimal TotalReturnAmount,
    decimal CashRefundAmount,
    decimal CustomerCreditAmount,
    decimal BalanceReductionAmount,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedByUserId,
    IReadOnlyList<SalesReturnLineResult> Lines,
    Guid? WarehouseId = null,
    string? WarehouseCode = null,
    string? WarehouseName = null);

// --- Customer Credit Ledger & Statement Contracts ---

public sealed record CustomerCreditEntryResult(
    Guid Id,
    Guid CustomerId,
    CustomerCreditEntryType EntryType,
    CustomerCreditDirection Direction,
    decimal Amount,
    decimal SignedAmount,
    Guid? SalesReturnId,
    Guid? SalesPaymentId,
    Guid? SalesInvoiceId,
    string? Notes,
    DateTimeOffset OccurredAtUtc,
    string PerformedByUserId);

public sealed record CustomerStatementCriteria(
    Guid CustomerId,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null);

public sealed record CustomerStatementRow(
    DateOnly TransactionDate,
    DateTimeOffset OccurredAtUtc,
    string DocumentNumber,
    CustomerStatementEntryType EntryType,
    string StatusLabel,
    bool IsVoided,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance,
    string? Notes);

public sealed record CustomerStatementResult(
    Guid CustomerId,
    string CustomerName,
    decimal CreditLimit,
    decimal OpeningBalance,
    decimal CurrentOutstanding,
    decimal AvailableCredit,
    decimal CustomerCreditBalance,
    IReadOnlyList<CustomerStatementRow> Rows,
    IReadOnlyList<CustomerCreditEntryResult> CreditEntries);

// --- Store & Use Case Ports ---

/// <summary>
/// Persistence port implemented in Phase 3 (SalesStore).
/// Phase 3 MUST enforce atomic transactions and sp_getapplock lock ordering:
/// Customer -> SalesInvoice -> sorted Inventory:Balance (ascending Guid).
/// For exchanges, Phase 3 MUST atomically create and establish both bidirectional links
/// (SalesInvoice.ExchangeForReturnId and SalesReturn.ExchangeSalesInvoiceId) in one transaction.
/// </summary>
public interface ISalesStore
{
    Task<SalesResult<VariantLookupResult>> LookupVariantAsync(
        string query,
        Guid? warehouseId = null,
        CancellationToken cancellationToken = default);

    Task<SalesResult<PagedResult<CustomerResult>>> SearchCustomersAsync(
        CustomerSearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<SalesResult<CustomerResult>> GetCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken);

    Task<SalesResult<Guid>> CreateCustomerAsync(
        CreateCustomerInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult> UpdateCustomerAsync(
        UpdateCustomerInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult> UpdateCustomerCreditLimitAsync(
        UpdateCustomerCreditLimitInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult> SetCustomerActiveAsync(
        Guid customerId,
        bool isActive,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult<PagedResult<SalesInvoiceSummaryResult>>> SearchInvoicesAsync(
        SalesInvoiceSearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<SalesResult<SalesInvoiceDetailResult>> GetInvoiceAsync(
        Guid invoiceId,
        CancellationToken cancellationToken);

    Task<SalesResult<Guid>> CreateInvoiceDraftAsync(
        CreateSalesInvoiceDraftInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult> UpdateInvoiceDraftAsync(
        UpdateSalesInvoiceDraftInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult> ApproveInvoiceDraftAsync(
        ApproveSalesInvoiceInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult> CancelInvoiceDraftAsync(
        Guid invoiceId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult<Guid>> CompletePosSaleAsync(
        CompletePosSaleInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult<PagedResult<SalesPaymentResult>>> SearchPaymentsAsync(
        SalesPaymentSearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<SalesResult<Guid>> RecordPaymentAsync(
        RecordSalesPaymentInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult> VoidPaymentAsync(
        VoidSalesPaymentInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult<PagedResult<SalesReturnSummaryResult>>> SearchReturnsAsync(
        SalesReturnSearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<SalesResult<SalesReturnDetailResult>> GetReturnAsync(
        Guid returnId,
        CancellationToken cancellationToken);

    Task<SalesResult<Guid>> CreateAndApproveReturnAsync(
        CreateSalesReturnInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<SalesResult<CustomerStatementResult>> GetCustomerStatementAsync(
        CustomerStatementCriteria criteria,
        CancellationToken cancellationToken);
}

public interface ISalesUseCases
{
    Task<SalesResult<VariantLookupResult>> LookupVariantAsync(
        string query,
        Guid? warehouseId = null,
        CancellationToken cancellationToken = default);

    Task<SalesResult<PagedResult<CustomerResult>>> SearchCustomersAsync(
        CustomerSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<SalesResult<CustomerResult>> GetCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken = default);

    Task<SalesResult<Guid>> CreateCustomerAsync(
        CreateCustomerInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult> UpdateCustomerAsync(
        UpdateCustomerInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult> UpdateCustomerCreditLimitAsync(
        UpdateCustomerCreditLimitInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult> SetCustomerActiveAsync(
        Guid customerId,
        bool isActive,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult<PagedResult<SalesInvoiceSummaryResult>>> SearchInvoicesAsync(
        SalesInvoiceSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<SalesResult<SalesInvoiceDetailResult>> GetInvoiceAsync(
        Guid invoiceId,
        CancellationToken cancellationToken = default);

    Task<SalesResult<Guid>> CreateInvoiceDraftAsync(
        CreateSalesInvoiceDraftInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult> UpdateInvoiceDraftAsync(
        UpdateSalesInvoiceDraftInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult> ApproveInvoiceDraftAsync(
        ApproveSalesInvoiceInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult> CancelInvoiceDraftAsync(
        Guid invoiceId,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult<Guid>> CompletePosSaleAsync(
        CompletePosSaleInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult<PagedResult<SalesPaymentResult>>> SearchPaymentsAsync(
        SalesPaymentSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<SalesResult<Guid>> RecordPaymentAsync(
        RecordSalesPaymentInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult> VoidPaymentAsync(
        VoidSalesPaymentInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult<PagedResult<SalesReturnSummaryResult>>> SearchReturnsAsync(
        SalesReturnSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<SalesResult<SalesReturnDetailResult>> GetReturnAsync(
        Guid returnId,
        CancellationToken cancellationToken = default);

    Task<SalesResult<Guid>> CreateAndApproveReturnAsync(
        CreateSalesReturnInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<SalesResult<CustomerStatementResult>> GetCustomerStatementAsync(
        CustomerStatementCriteria criteria,
        CancellationToken cancellationToken = default);
}
