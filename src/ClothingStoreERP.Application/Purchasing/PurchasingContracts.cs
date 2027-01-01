using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Application.Purchasing;

public static class PurchasingDefaults
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const string CurrencyCode = PurchaseInvoice.DefaultCurrency;
}

public enum PurchasingOutcome
{
    Succeeded,
    ValidationFailed,
    InsufficientStock,
    Conflict,
    NotFound,
    Failure,
    Cancelled
}

public enum InvoicePaymentState
{
    Unpaid = 0,
    PartiallyPaid = 1,
    Paid = 2
}

public sealed record PurchasingError(
    string Code,
    string? Field = null,
    string? Message = null,
    string? Sku = null,
    decimal? RequestedQuantity = null,
    decimal? AvailableQuantity = null,
    decimal? RemainingBalance = null);

public sealed record PurchasingResult(PurchasingOutcome Outcome, IReadOnlyList<PurchasingError>? Errors = null)
{
    public static PurchasingResult Success() => new(PurchasingOutcome.Succeeded);

    public static PurchasingResult Validation(params PurchasingError[] errors) =>
        new(PurchasingOutcome.ValidationFailed, errors);

    public static PurchasingResult InsufficientStock(
        string sku,
        decimal requestedQuantity,
        decimal availableQuantity,
        string? field = null,
        string? message = null) =>
        new(
            PurchasingOutcome.InsufficientStock,
            [new PurchasingError(
                "InsufficientStock",
                field,
                message ?? $"Insufficient stock for SKU '{sku}'. Requested: {requestedQuantity}, available: {availableQuantity}.",
                sku,
                requestedQuantity,
                availableQuantity)]);

    public static PurchasingResult Conflict(string code, string? field = null, string? message = null) =>
        new(PurchasingOutcome.Conflict, [new PurchasingError(code, field, message)]);

    public static PurchasingResult NotFound(string code, string? field = null, string? message = null) =>
        new(PurchasingOutcome.NotFound, [new PurchasingError(code, field, message)]);

    public static PurchasingResult Failure(string code, string? message = null) =>
        new(PurchasingOutcome.Failure, [new PurchasingError(code, null, message)]);

    public static PurchasingResult Cancelled() => new(PurchasingOutcome.Cancelled);
}

public sealed record PurchasingResult<T>(
    PurchasingOutcome Outcome,
    T? Value = default,
    IReadOnlyList<PurchasingError>? Errors = null)
{
    public static PurchasingResult<T> Success(T value) => new(PurchasingOutcome.Succeeded, value);

    public static PurchasingResult<T> Validation(params PurchasingError[] errors) =>
        new(PurchasingOutcome.ValidationFailed, default, errors);

    public static PurchasingResult<T> InsufficientStock(
        string sku,
        decimal requestedQuantity,
        decimal availableQuantity,
        string? field = null,
        string? message = null) =>
        new(
            PurchasingOutcome.InsufficientStock,
            default,
            [new PurchasingError(
                "InsufficientStock",
                field,
                message ?? $"Insufficient stock for SKU '{sku}'. Requested: {requestedQuantity}, available: {availableQuantity}.",
                sku,
                requestedQuantity,
                availableQuantity)]);

    public static PurchasingResult<T> Conflict(string code, string? field = null, string? message = null) =>
        new(PurchasingOutcome.Conflict, default, [new PurchasingError(code, field, message)]);

    public static PurchasingResult<T> NotFound(string code, string? field = null, string? message = null) =>
        new(PurchasingOutcome.NotFound, default, [new PurchasingError(code, field, message)]);

    public static PurchasingResult<T> Failure(string code, string? message = null) =>
        new(PurchasingOutcome.Failure, default, [new PurchasingError(code, null, message)]);

    public static PurchasingResult<T> Cancelled() => new(PurchasingOutcome.Cancelled);
}

// --- Supplier Contracts ---

public sealed record CreateSupplierInput(
    string Name,
    string? Phone = null,
    string? Email = null,
    string? Address = null,
    string? Notes = null);

public sealed record UpdateSupplierInput(
    Guid SupplierId,
    string Name,
    string? Phone = null,
    string? Email = null,
    string? Address = null,
    string? Notes = null);

public sealed record SupplierSearchCriteria(
    string? Name = null,
    bool? IsActive = null,
    int PageNumber = 1,
    int PageSize = PurchasingDefaults.DefaultPageSize);

public sealed record SupplierResult(
    Guid Id,
    string Name,
    string? Phone,
    string? Email,
    string? Address,
    string? Notes,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId,
    DateTimeOffset? UpdatedAtUtc,
    string? UpdatedByUserId);

// --- Purchase Invoice Contracts ---

public sealed record PurchaseInvoiceLineInput(
    Guid ProductVariantId,
    decimal Quantity,
    decimal AcceptedQuantity,
    decimal RejectedQuantity,
    decimal UnitPurchasePrice,
    string? RejectionReason = null,
    Guid? ProductId = null,
    Guid? UnitOfMeasureId = null);

public sealed record CreatePurchaseInvoiceInput(
    Guid SupplierId,
    DateOnly InvoiceDate,
    IReadOnlyList<PurchaseInvoiceLineInput> Lines,
    string? SupplierInvoiceNumber = null,
    DiscountType DiscountType = DiscountType.None,
    decimal DiscountValue = 0m,
    string? Notes = null,
    decimal InitialPaidAmount = 0m,
    PaymentMethod? InitialPaymentMethod = null,
    string? InitialPaymentReferenceNumber = null,
    Guid? WarehouseId = null);

public sealed record UpdatePurchaseInvoiceInput(
    Guid InvoiceId,
    Guid SupplierId,
    DateOnly InvoiceDate,
    IReadOnlyList<PurchaseInvoiceLineInput> Lines,
    string? SupplierInvoiceNumber = null,
    DiscountType DiscountType = DiscountType.None,
    decimal DiscountValue = 0m,
    string? Notes = null,
    decimal InitialPaidAmount = 0m,
    PaymentMethod? InitialPaymentMethod = null,
    string? InitialPaymentReferenceNumber = null,
    Guid? WarehouseId = null);

public sealed record PurchaseInvoiceSearchCriteria(
    Guid? SupplierId = null,
    PurchaseInvoiceStatus? Status = null,
    string? InvoiceNumber = null,
    string? SupplierInvoiceNumber = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int PageNumber = 1,
    int PageSize = PurchasingDefaults.DefaultPageSize,
    Guid? WarehouseId = null);

public sealed record PurchaseInvoiceLineResult(
    Guid Id,
    Guid ProductId,
    string ProductName,
    Guid ProductVariantId,
    string SkuSnapshot,
    string CurrentSku,
    decimal Quantity,
    decimal AcceptedQuantity,
    decimal RejectedQuantity,
    decimal UnitPurchasePrice,
    decimal LineTotal,
    string? RejectionReason,
    decimal AlreadyReturnedQuantity,
    decimal RemainingReturnableQuantity,
    Guid? UnitOfMeasureId = null,
    string? UnitNameSnapshot = null,
    decimal ConversionFactorSnapshot = 1m,
    decimal BaseQuantity = 0m,
    decimal BaseAcceptedQuantity = 0m);

public sealed record PurchaseInvoiceSummaryResult(
    Guid Id,
    string InvoiceNumber,
    string? SupplierInvoiceNumber,
    Guid SupplierId,
    string SupplierName,
    DateOnly InvoiceDate,
    PurchaseInvoiceStatus Status,
    decimal FinalTotal,
    decimal TotalReturned,
    decimal TotalPaid,
    decimal RemainingBalance,
    decimal CreditDueInformational,
    InvoicePaymentState PaymentState,
    string Currency,
    int LineCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ApprovedAtUtc,
    Guid? WarehouseId = null,
    string? WarehouseCode = null,
    string? WarehouseName = null,
    decimal TotalCreditSettled = 0m);

public sealed record PurchaseInvoiceDetailResult(
    Guid Id,
    string InvoiceNumber,
    string? SupplierInvoiceNumber,
    Guid SupplierId,
    string SupplierName,
    bool SupplierIsActive,
    DateOnly InvoiceDate,
    PurchaseInvoiceStatus Status,
    DiscountType DiscountType,
    decimal DiscountValue,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal FinalTotal,
    decimal TotalReturned,
    decimal TotalPaid,
    decimal NetPayable,
    decimal RemainingBalance,
    decimal CreditDueInformational,
    InvoicePaymentState PaymentState,
    string Currency,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId,
    DateTimeOffset? UpdatedAtUtc,
    string? UpdatedByUserId,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedByUserId,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledByUserId,
    IReadOnlyList<PurchaseInvoiceLineResult> Lines,
    IReadOnlyList<SupplierPaymentResult> Payments,
    IReadOnlyList<PurchaseReturnSummaryResult> Returns,
    decimal InitialPaidAmount = 0m,
    PaymentMethod? InitialPaymentMethod = null,
    string? InitialPaymentReferenceNumber = null,
    Guid? WarehouseId = null,
    string? WarehouseCode = null,
    string? WarehouseName = null,
    decimal TotalCreditSettled = 0m,
    decimal ReturnCreditsIssued = 0m);

// --- Supplier Payment Contracts ---

public sealed record RecordSupplierPaymentInput(
    Guid PurchaseInvoiceId,
    decimal Amount,
    DateOnly PaymentDate,
    PaymentMethod PaymentMethod,
    string? ReferenceNumber = null,
    string? Notes = null);

public sealed record VoidSupplierPaymentInput(
    Guid PaymentId,
    string Reason);

public sealed record SupplierPaymentSearchCriteria(
    Guid? PurchaseInvoiceId = null,
    Guid? SupplierId = null,
    PaymentMethod? PaymentMethod = null,
    SupplierPaymentStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int PageNumber = 1,
    int PageSize = PurchasingDefaults.DefaultPageSize);

public sealed record SupplierPaymentResult(
    Guid Id,
    string PaymentNumber,
    Guid PurchaseInvoiceId,
    string InvoiceNumber,
    Guid SupplierId,
    string SupplierName,
    decimal Amount,
    string Currency,
    DateOnly PaymentDate,
    PaymentMethod PaymentMethod,
    SupplierPaymentStatus Status,
    string? ReferenceNumber,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId,
    DateTimeOffset? VoidedAtUtc,
    string? VoidedByUserId,
    string? VoidReason);

// --- Purchase Return Contracts ---

public sealed record PurchaseReturnLineInput(
    Guid PurchaseInvoiceLineId,
    decimal ReturnQuantity,
    string? Notes = null);

public sealed record CreatePurchaseReturnInput(
    Guid PurchaseInvoiceId,
    DateOnly ReturnDate,
    string Reason,
    IReadOnlyList<PurchaseReturnLineInput> Lines,
    string? Notes = null,
    Guid? WarehouseId = null);

public sealed record UpdatePurchaseReturnInput(
    Guid ReturnId,
    DateOnly ReturnDate,
    string Reason,
    IReadOnlyList<PurchaseReturnLineInput> Lines,
    string? Notes = null,
    Guid? WarehouseId = null);

public sealed record PurchaseReturnSearchCriteria(
    Guid? PurchaseInvoiceId = null,
    Guid? SupplierId = null,
    PurchaseReturnStatus? Status = null,
    string? ReturnNumber = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int PageNumber = 1,
    int PageSize = PurchasingDefaults.DefaultPageSize,
    Guid? WarehouseId = null);

public sealed record ImmediateSupplierRefundInput(
    decimal Amount,
    PaymentMethod PaymentMethod,
    string? ReferenceNumber = null,
    string? Notes = null,
    DateOnly? RefundDate = null);

public sealed record ReturnableInvoiceLineResult(
    Guid PurchaseInvoiceLineId,
    Guid ProductId,
    string ProductName,
    Guid ProductVariantId,
    string Sku,
    decimal AcceptedQuantity,
    decimal AlreadyReturnedQuantity,
    decimal RemainingReturnableQuantity,
    decimal AvailableStockQuantity,
    decimal UnitPurchasePrice,
    decimal ReceivedDiscountShare = 0m,
    decimal PreviouslyReversedDiscount = 0m,
    Guid? UnitOfMeasureId = null,
    string? UnitNameSnapshot = null,
    decimal ConversionFactorSnapshot = 1m,
    decimal AvailableStockBaseQuantity = 0m);

public sealed record PurchaseReturnLineResult(
    Guid Id,
    Guid PurchaseInvoiceLineId,
    Guid ProductId,
    string ProductName,
    Guid ProductVariantId,
    string SkuSnapshot,
    string CurrentSku,
    decimal ReturnQuantity,
    decimal UnitPurchasePrice,
    decimal ReturnAmount,
    string? Notes,
    string? UnitNameSnapshot = null,
    decimal ConversionFactorSnapshot = 1m,
    decimal BaseQuantity = 0m,
    decimal GrossReturnAmount = 0m,
    decimal ProratedDiscountAmount = 0m);

public sealed record PurchaseReturnSummaryResult(
    Guid Id,
    string ReturnNumber,
    Guid PurchaseInvoiceId,
    string InvoiceNumber,
    Guid SupplierId,
    string SupplierName,
    DateOnly ReturnDate,
    PurchaseReturnStatus Status,
    string Reason,
    decimal TotalReturnAmount,
    int LineCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ApprovedAtUtc,
    Guid? WarehouseId = null,
    string? WarehouseCode = null,
    string? WarehouseName = null);

public sealed record PurchaseReturnDetailResult(
    Guid Id,
    string ReturnNumber,
    Guid PurchaseInvoiceId,
    string InvoiceNumber,
    Guid SupplierId,
    string SupplierName,
    DateOnly ReturnDate,
    PurchaseReturnStatus Status,
    string Reason,
    string? Notes,
    decimal TotalReturnAmount,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId,
    DateTimeOffset? UpdatedAtUtc,
    string? UpdatedByUserId,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedByUserId,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledByUserId,
    IReadOnlyList<PurchaseReturnLineResult> Lines,
    Guid? WarehouseId = null,
    string? WarehouseCode = null,
    string? WarehouseName = null,
    decimal GrossTotalReturnAmount = 0m,
    decimal TotalProratedDiscountAmount = 0m);

// --- Store Port & Use Cases Interface ---

public interface IPurchasingStore
{
    // Suppliers
    Task<PurchasingResult<PagedResult<SupplierResult>>> SearchSuppliersAsync(
        SupplierSearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<PurchasingResult<SupplierResult>> GetSupplierAsync(
        Guid supplierId,
        CancellationToken cancellationToken);

    Task<PurchasingResult<Guid>> CreateSupplierAsync(
        CreateSupplierInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> UpdateSupplierAsync(
        UpdateSupplierInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> SetSupplierActiveStateAsync(
        Guid supplierId,
        bool isActive,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    // Purchase Invoices
    Task<PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>> SearchInvoicesAsync(
        PurchaseInvoiceSearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<PurchasingResult<PurchaseInvoiceDetailResult>> GetInvoiceAsync(
        Guid invoiceId,
        CancellationToken cancellationToken);

    Task<PurchasingResult<Guid>> CreatePurchaseInvoiceDraftAsync(
        CreatePurchaseInvoiceInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> UpdatePurchaseInvoiceDraftAsync(
        UpdatePurchaseInvoiceInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> ApprovePurchaseInvoiceAsync(
        Guid invoiceId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> CancelPurchaseInvoiceAsync(
        Guid invoiceId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    // Supplier Payments
    Task<PurchasingResult<PagedResult<SupplierPaymentResult>>> SearchPaymentsAsync(
        SupplierPaymentSearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<PurchasingResult<SupplierPaymentResult>> GetPaymentAsync(
        Guid paymentId,
        CancellationToken cancellationToken);

    Task<PurchasingResult<Guid>> RecordSupplierPaymentAsync(
        RecordSupplierPaymentInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> VoidSupplierPaymentAsync(
        VoidSupplierPaymentInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    // Purchase Returns
    Task<PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>> SearchReturnsAsync(
        PurchaseReturnSearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<PurchasingResult<PurchaseReturnDetailResult>> GetReturnAsync(
        Guid returnId,
        CancellationToken cancellationToken);

    Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> GetReturnableInvoiceLinesAsync(
        Guid invoiceId,
        CancellationToken cancellationToken);

    Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> GetReturnableInvoiceLinesAsync(
        Guid invoiceId,
        Guid? warehouseId,
        CancellationToken cancellationToken)
        => GetReturnableInvoiceLinesAsync(invoiceId, cancellationToken);

    Task<PurchasingResult<Guid>> CreatePurchaseReturnDraftAsync(
        CreatePurchaseReturnInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> UpdatePurchaseReturnDraftAsync(
        UpdatePurchaseReturnInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> ApprovePurchaseReturnAsync(
        Guid returnId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult<Guid>> CreateAndApprovePurchaseReturnAsync(
        CreatePurchaseReturnInput input,
        ImmediateSupplierRefundInput? immediateRefund,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> UpdateAndApprovePurchaseReturnAsync(
        UpdatePurchaseReturnInput input,
        ImmediateSupplierRefundInput? immediateRefund,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> ApprovePurchaseReturnWithRefundAsync(
        Guid returnId,
        ImmediateSupplierRefundInput? immediateRefund,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> CancelPurchaseReturnAsync(
        Guid returnId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    // Supplier Credits & Refunds (Phase 4 / ACC-OQ-06)
    Task<PurchasingResult<SupplierPayableSummaryResult>> GetSupplierPayableSummaryAsync(
        Guid supplierId,
        CancellationToken cancellationToken);

    Task<PurchasingResult<decimal>> GetSupplierCreditBalanceAsync(
        Guid supplierId,
        CancellationToken cancellationToken);

    Task<PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>> GetSupplierCreditEntriesAsync(
        Guid supplierId,
        CancellationToken cancellationToken);

    Task<PurchasingResult<PagedResult<SupplierCreditEntryResult>>> SearchSupplierCreditEntriesAsync(
        SupplierCreditEntrySearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<PurchasingResult<Guid>> SettleSupplierCreditAsync(
        SettleSupplierCreditInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult<Guid>> RecordSupplierRefundAsync(
        RecordSupplierRefundInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult> VoidSupplierRefundAsync(
        VoidSupplierRefundInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<PurchasingResult<PagedResult<SupplierRefundResult>>> SearchSupplierRefundsAsync(
        SupplierRefundSearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<PurchasingResult<SupplierStatementResult>> GetSupplierStatementAsync(
        SupplierStatementCriteria criteria,
        CancellationToken cancellationToken)
        => Task.FromResult(PurchasingResult<SupplierStatementResult>.Failure("NotImplemented"));
}

public enum SupplierStatementEntryType
{
    PurchaseInvoice = 1,
    SupplierPayment = 2,
    PurchaseReturn = 3,
    CreditSettlement = 4,
    SupplierRefund = 5,
    OpeningBalance = 6
}

public sealed record SupplierStatementCriteria(
    Guid SupplierId,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null);

public sealed record SupplierStatementRow(
    DateOnly TransactionDate,
    DateTimeOffset OccurredAtUtc,
    string DocumentNumber,
    SupplierStatementEntryType EntryType,
    string StatusLabel,
    bool IsVoided,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance,
    decimal? ReferenceAmount,
    string? Notes,
    Guid? TargetId = null);

public sealed record SupplierStatementResult(
    Guid SupplierId,
    string SupplierName,
    DateOnly? FromDate,
    DateOnly? ToDate,
    decimal OpeningBalance,
    decimal TotalPeriodDebit,
    decimal TotalPeriodCredit,
    decimal ClosingBalance,
    decimal UnpaidPayableBalance,
    decimal SupplierCreditBalance,
    decimal NetBalance,
    IReadOnlyList<SupplierStatementRow> Rows,
    IReadOnlyList<SupplierCreditEntryResult> CreditEntries);

public sealed record SupplierPayableSummaryResult(
    decimal UnpaidPayableBalance,
    int OpenInvoiceCount,
    IReadOnlyList<PurchaseInvoiceSummaryResult> OpenInvoices);

public sealed record SupplierCreditEntrySearchCriteria(
    Guid SupplierId,
    int PageNumber = 1,
    int PageSize = PurchasingDefaults.DefaultPageSize,
    SupplierCreditEntryType? EntryType = null,
    SupplierCreditDirection? Direction = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null);

public sealed record SupplierCreditEntryResult(
    Guid Id,
    Guid SupplierId,
    SupplierCreditEntryType EntryType,
    SupplierCreditDirection Direction,
    decimal Amount,
    Guid? PurchaseReturnId,
    Guid? PurchaseInvoiceId,
    Guid? SupplierRefundId,
    string? Notes,
    DateTimeOffset OccurredAtUtc,
    string PerformedByUserId);

public sealed record SettleSupplierCreditInput(
    Guid PurchaseInvoiceId,
    decimal Amount,
    DateOnly SettlementDate,
    string? Notes = null,
    Guid? ExpectedSupplierId = null);

public sealed record RecordSupplierRefundInput(
    Guid SupplierId,
    decimal Amount,
    DateOnly RefundDate,
    PaymentMethod PaymentMethod,
    Guid? PurchaseReturnId = null,
    string? ReferenceNumber = null,
    string? Notes = null);

public sealed record VoidSupplierRefundInput(
    Guid RefundId,
    string Reason);

public sealed record SupplierRefundSearchCriteria(
    Guid? SupplierId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int PageNumber = 1,
    int PageSize = PurchasingDefaults.DefaultPageSize,
    PaymentMethod? PaymentMethod = null,
    SupplierRefundStatus? Status = null);

public sealed record SupplierRefundResult(
    Guid Id,
    string RefundNumber,
    Guid SupplierId,
    string SupplierName,
    Guid? PurchaseReturnId,
    decimal Amount,
    string Currency,
    DateOnly RefundDate,
    PaymentMethod PaymentMethod,
    string? ReferenceNumber,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId,
    SupplierRefundStatus Status = SupplierRefundStatus.Active,
    DateTimeOffset? VoidedAtUtc = null,
    string? VoidedByUserId = null,
    string? VoidReason = null);

public interface IPurchasingUseCases
{
    // Suppliers
    Task<PurchasingResult<PagedResult<SupplierResult>>> SearchSuppliersAsync(
        SupplierSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<SupplierResult>> GetSupplierAsync(
        Guid supplierId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<Guid>> CreateSupplierAsync(
        CreateSupplierInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> UpdateSupplierAsync(
        UpdateSupplierInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> ActivateSupplierAsync(
        Guid supplierId,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> DeactivateSupplierAsync(
        Guid supplierId,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    // Purchase Invoices
    Task<PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>> SearchInvoicesAsync(
        PurchaseInvoiceSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<PurchaseInvoiceDetailResult>> GetInvoiceAsync(
        Guid invoiceId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<Guid>> CreatePurchaseInvoiceDraftAsync(
        CreatePurchaseInvoiceInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> UpdatePurchaseInvoiceDraftAsync(
        UpdatePurchaseInvoiceInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> ApprovePurchaseInvoiceAsync(
        Guid invoiceId,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> CancelPurchaseInvoiceAsync(
        Guid invoiceId,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    // Supplier Payments
    Task<PurchasingResult<PagedResult<SupplierPaymentResult>>> SearchPaymentsAsync(
        SupplierPaymentSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<SupplierPaymentResult>> GetPaymentAsync(
        Guid paymentId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<Guid>> RecordSupplierPaymentAsync(
        RecordSupplierPaymentInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> VoidSupplierPaymentAsync(
        VoidSupplierPaymentInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    // Purchase Returns
    Task<PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>> SearchReturnsAsync(
        PurchaseReturnSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<PurchaseReturnDetailResult>> GetReturnAsync(
        Guid returnId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> GetReturnableInvoiceLinesAsync(
        Guid invoiceId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> GetReturnableInvoiceLinesAsync(
        Guid invoiceId,
        Guid? warehouseId,
        CancellationToken cancellationToken = default)
        => GetReturnableInvoiceLinesAsync(invoiceId, cancellationToken);

    Task<PurchasingResult<Guid>> CreatePurchaseReturnDraftAsync(
        CreatePurchaseReturnInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> UpdatePurchaseReturnDraftAsync(
        UpdatePurchaseReturnInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> ApprovePurchaseReturnAsync(
        Guid returnId,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<Guid>> CreateAndApprovePurchaseReturnAsync(
        CreatePurchaseReturnInput input,
        ImmediateSupplierRefundInput? immediateRefund,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> UpdateAndApprovePurchaseReturnAsync(
        UpdatePurchaseReturnInput input,
        ImmediateSupplierRefundInput? immediateRefund,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> ApprovePurchaseReturnWithRefundAsync(
        Guid returnId,
        ImmediateSupplierRefundInput? immediateRefund,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> CancelPurchaseReturnAsync(
        Guid returnId,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    // Supplier Credits & Refunds (Phase 4 / ACC-OQ-06)
    Task<PurchasingResult<SupplierPayableSummaryResult>> GetSupplierPayableSummaryAsync(
        Guid supplierId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<decimal>> GetSupplierCreditBalanceAsync(
        Guid supplierId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>> GetSupplierCreditEntriesAsync(
        Guid supplierId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<PagedResult<SupplierCreditEntryResult>>> SearchSupplierCreditEntriesAsync(
        SupplierCreditEntrySearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<Guid>> SettleSupplierCreditAsync(
        SettleSupplierCreditInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<Guid>> RecordSupplierRefundAsync(
        RecordSupplierRefundInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult> VoidSupplierRefundAsync(
        VoidSupplierRefundInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<PagedResult<SupplierRefundResult>>> SearchSupplierRefundsAsync(
        SupplierRefundSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<PurchasingResult<SupplierStatementResult>> GetSupplierStatementAsync(
        SupplierStatementCriteria criteria,
        CancellationToken cancellationToken = default)
        => Task.FromResult(PurchasingResult<SupplierStatementResult>.Failure("NotImplemented"));
}
