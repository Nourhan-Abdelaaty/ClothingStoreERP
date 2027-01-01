using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Web.Resources;

namespace ClothingStoreERP.Web.Models;

// --- Suppliers ---

public sealed class SupplierSearchViewModel
{
    public string? Name { get; set; }
    public bool? IsActive { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = PurchasingDefaults.DefaultPageSize;
    public PagedResult<SupplierResult> Results { get; set; } = new([], 1, PurchasingDefaults.DefaultPageSize, 0);
}

public sealed class SupplierFormViewModel
{
    public Guid? Id { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_SupplierNameRequired))]
    [StringLength(Supplier.NameMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_SupplierNameMaxLength))]
    public string Name { get; set; } = string.Empty;

    [StringLength(Supplier.PhoneMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength50))]
    public string? Phone { get; set; }

    [EmailAddress(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_EmailInvalid))]
    [StringLength(Supplier.EmailMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength254))]
    public string? Email { get; set; }

    [StringLength(Supplier.AddressMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength500))]
    public string? Address { get; set; }

    [StringLength(Supplier.NotesMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength1000))]
    public string? Notes { get; set; }

    public bool IsActive { get; set; } = true;
}

// --- Purchase Invoices ---

public sealed class PurchaseInvoiceSearchViewModel
{
    public Guid? SupplierId { get; set; }
    public PurchaseInvoiceStatus? Status { get; set; }
    public string? InvoiceNumber { get; set; }
    public string? SupplierInvoiceNumber { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = PurchasingDefaults.DefaultPageSize;
    public Guid? WarehouseId { get; set; }
    public IReadOnlyList<ClothingStoreERP.Application.Inventory.WarehouseSummaryResult> Warehouses { get; set; } = [];
    public IReadOnlyList<SupplierResult> Suppliers { get; set; } = [];
    public PagedResult<PurchaseInvoiceSummaryResult> Results { get; set; } = new([], 1, PurchasingDefaults.DefaultPageSize, 0);
}

public sealed class PurchaseInvoiceLineFormViewModel
{
    public Guid ProductVariantId { get; set; }
    public Guid? UnitOfMeasureId { get; set; }
    public decimal Quantity { get; set; }
    public decimal AcceptedQuantity { get; set; }
    public decimal RejectedQuantity { get; set; }
    public decimal UnitPurchasePrice { get; set; }

    [StringLength(PurchaseInvoiceLine.RejectionReasonMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength500))]
    public string? RejectionReason { get; set; }
}

public sealed record VariantOptionViewModel(
    Guid VariantId,
    string Label,
    decimal? DefaultPurchasePrice = null);

public sealed class PurchaseInvoiceFormViewModel
{
    public Guid? Id { get; set; }
    public string? SystemInvoiceNumber { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_SupplierRequired))]
    public Guid SupplierId { get; set; }

    public Guid? WarehouseId { get; set; }
    public IReadOnlyList<ClothingStoreERP.Application.Inventory.WarehouseSummaryResult> Warehouses { get; set; } = [];

    [StringLength(PurchaseInvoice.SupplierInvoiceNumberMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength100))]
    public string? SupplierInvoiceNumber { get; set; }

    [Required]
    public DateOnly InvoiceDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    public DiscountType DiscountType { get; set; } = DiscountType.None;
    public decimal DiscountValue { get; set; }

    public decimal InitialPaidAmount { get; set; }
    public PaymentMethod? InitialPaymentMethod { get; set; } = PaymentMethod.Cash;

    [StringLength(SupplierPayment.ReferenceNumberMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength100))]
    public string? InitialPaymentReferenceNumber { get; set; }

    [StringLength(PurchaseInvoice.NotesMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength1000))]
    public string? Notes { get; set; }

    public List<PurchaseInvoiceLineFormViewModel> Lines { get; set; } = [new()];
    public IReadOnlyList<SupplierResult> Suppliers { get; set; } = [];
    public IReadOnlyList<VariantOptionViewModel> Variants { get; set; } = [];
    public Dictionary<Guid, IReadOnlyList<ClothingStoreERP.Application.Catalog.ProductVariantUnitResult>> VariantUnitsByVariantId { get; set; } = [];
}

public sealed class PurchaseInvoiceDetailsViewModel
{
    public PurchaseInvoiceDetailResult? Invoice { get; set; }
    public bool DefaultWarehouseMissing { get; set; }
    public decimal SupplierCreditBalance { get; set; }
    public RecordPaymentFormViewModel NewPayment { get; set; } = new();
}

// --- Supplier Payments ---

public sealed class SupplierPaymentSearchViewModel
{
    public Guid? SupplierId { get; set; }
    public Guid? PurchaseInvoiceId { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }
    public SupplierPaymentStatus? Status { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = PurchasingDefaults.DefaultPageSize;
    public IReadOnlyList<SupplierResult> Suppliers { get; set; } = [];
    public PagedResult<SupplierPaymentResult> Results { get; set; } = new([], 1, PurchasingDefaults.DefaultPageSize, 0);
}

public sealed class RecordPaymentFormViewModel
{
    [Required]
    public Guid PurchaseInvoiceId { get; set; }

    [Range(0.01, double.MaxValue, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_PaymentAmountPositive))]
    public decimal Amount { get; set; }

    [Required]
    public DateOnly PaymentDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_PaymentMethodRequired))]
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;

    [StringLength(SupplierPayment.ReferenceNumberMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength100))]
    public string? ReferenceNumber { get; set; }

    [StringLength(SupplierPayment.NotesMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength1000))]
    public string? Notes { get; set; }
}

public sealed class CreateSupplierPaymentViewModel
{
    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_SupplierRequired))]
    public Guid? SupplierId { get; set; }

    [Required]
    public Guid PurchaseInvoiceId { get; set; }

    [Range(0.01, double.MaxValue, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_PaymentAmountPositive))]
    public decimal Amount { get; set; }

    [Required]
    public DateOnly PaymentDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_PaymentMethodRequired))]
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;

    [StringLength(SupplierPayment.ReferenceNumberMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength100))]
    public string? ReferenceNumber { get; set; }

    [StringLength(SupplierPayment.NotesMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength1000))]
    public string? Notes { get; set; }

    public IReadOnlyList<SupplierResult> Suppliers { get; set; } = [];
    public IReadOnlyList<PurchaseInvoiceSummaryResult> EligibleInvoices { get; set; } = [];
}

public sealed class VoidPaymentFormViewModel
{
    [Required]
    public Guid PaymentId { get; set; }

    public Guid? ReturnInvoiceId { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_VoidReasonRequired))]
    [StringLength(SupplierPayment.VoidReasonMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength500))]
    public string Reason { get; set; } = string.Empty;
}

// --- Purchase Returns ---

public sealed class PurchaseReturnSearchViewModel
{
    public Guid? SupplierId { get; set; }
    public Guid? PurchaseInvoiceId { get; set; }
    public PurchaseReturnStatus? Status { get; set; }
    public string? ReturnNumber { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = PurchasingDefaults.DefaultPageSize;
    public Guid? WarehouseId { get; set; }
    public IReadOnlyList<ClothingStoreERP.Application.Inventory.WarehouseSummaryResult> Warehouses { get; set; } = [];
    public IReadOnlyList<SupplierResult> Suppliers { get; set; } = [];
    public PagedResult<PurchaseReturnSummaryResult> Results { get; set; } = new([], 1, PurchasingDefaults.DefaultPageSize, 0);
}

public sealed class PurchaseReturnLineFormViewModel
{
    public Guid PurchaseInvoiceLineId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? UnitNameSnapshot { get; set; }
    public decimal ConversionFactorSnapshot { get; set; } = 1m;
    public decimal AcceptedQuantity { get; set; }
    public decimal AlreadyReturnedQuantity { get; set; }
    public decimal RemainingReturnableQuantity { get; set; }
    public decimal AvailableStockQuantity { get; set; }
    public decimal AvailableStockBaseQuantity { get; set; }
    public decimal UnitPurchasePrice { get; set; }
    public decimal ReceivedDiscountShare { get; set; }
    public decimal PreviouslyReversedDiscount { get; set; }
    public decimal ReturnQuantity { get; set; }

    [StringLength(PurchaseReturnLine.NotesMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength1000))]
    public string? Notes { get; set; }
}

public sealed class PurchaseReturnFormViewModel
{
    public Guid? Id { get; set; }
    public string? ReturnNumber { get; set; }
    public Guid PurchaseInvoiceId { get; set; }
    public string? InvoiceNumber { get; set; }
    public string? SupplierName { get; set; }
    public Guid SupplierId { get; set; }
    public decimal InvoiceDiscountAmount { get; set; }
    public decimal InvoiceRemainingBalance { get; set; }
    public decimal SupplierCreditBalance { get; set; }
    public Guid? WarehouseId { get; set; }
    public IReadOnlyList<ClothingStoreERP.Application.Inventory.WarehouseSummaryResult> Warehouses { get; set; } = [];

    [Required]
    public DateOnly ReturnDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_ReturnReasonRequired))]
    [StringLength(PurchaseReturn.ReasonMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength500))]
    public string Reason { get; set; } = string.Empty;

    [StringLength(PurchaseReturn.NotesMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength1000))]
    public string? Notes { get; set; }

    [Range(0, double.MaxValue, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_InitialPaidAmountNegative))]
    public decimal RefundAmount { get; set; }

    public PaymentMethod RefundPaymentMethod { get; set; } = PaymentMethod.Cash;

    public DateOnly? RefundDate { get; set; }

    [StringLength(SupplierRefund.ReferenceNumberMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength100))]
    public string? RefundReferenceNumber { get; set; }

    [StringLength(SupplierRefund.NotesMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength1000))]
    public string? RefundNotes { get; set; }

    public string SubmitAction { get; set; } = "draft";

    public List<PurchaseReturnLineFormViewModel> Lines { get; set; } = [];
    public bool DefaultWarehouseMissing { get; set; }
}

public sealed class PurchaseReturnDetailsViewModel
{
    public PurchaseReturnDetailResult? Return { get; set; }
    public bool DefaultWarehouseMissing { get; set; }
    public decimal SupplierCreditBalance { get; set; }
    public decimal InvoiceRemainingBalance { get; set; }
}

// --- Supplier Details, Credit Settlement & Refunds (MVP-02 / G-05) ---

public sealed class SupplierDetailsViewModel
{
    public SupplierResult? Supplier { get; set; }
    public decimal UnpaidPayableBalance { get; set; }
    public int OpenInvoiceCount { get; set; }
    public int OpenInvoicesPageNumber { get; set; } = 1;
    public int OpenInvoicesPageSize { get; set; } = 10;
    public decimal SupplierCreditBalance { get; set; }
    public IReadOnlyList<PurchaseInvoiceSummaryResult> OpenInvoices { get; set; } = [];
    public PagedResult<SupplierPaymentResult> Payments { get; set; } = new([], 1, PurchasingDefaults.DefaultPageSize, 0);
    public PagedResult<SupplierCreditEntryResult> CreditEntries { get; set; } = new([], 1, PurchasingDefaults.DefaultPageSize, 0);
    public PagedResult<SupplierRefundResult> Refunds { get; set; } = new([], 1, PurchasingDefaults.DefaultPageSize, 0);
}

public sealed class SupplierCreditLedgerSearchViewModel
{
    public Guid SupplierId { get; set; }
    public SupplierResult? Supplier { get; set; }
    public decimal SupplierCreditBalance { get; set; }
    public SupplierCreditEntryType? EntryType { get; set; }
    public SupplierCreditDirection? Direction { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = PurchasingDefaults.DefaultPageSize;
    public PagedResult<SupplierCreditEntryResult> Results { get; set; } = new([], 1, PurchasingDefaults.DefaultPageSize, 0);
}

public sealed class VoidSupplierRefundFormViewModel
{
    [Required]
    public Guid RefundId { get; set; }

    public Guid? ReturnSupplierId { get; set; }

    public string? ReturnTo { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_VoidReasonRequired))]
    [StringLength(SupplierRefund.VoidReasonMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength500))]
    public string Reason { get; set; } = string.Empty;
}

public sealed class SupplierRefundSearchViewModel
{
    public Guid? SupplierId { get; set; }
    public SupplierResult? SelectedSupplier { get; set; }
    public decimal SelectedSupplierCreditBalance { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }
    public SupplierRefundStatus? Status { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = PurchasingDefaults.DefaultPageSize;
    public IReadOnlyList<SupplierResult> Suppliers { get; set; } = [];
    public PagedResult<SupplierRefundResult> Results { get; set; } = new([], 1, PurchasingDefaults.DefaultPageSize, 0);
}

public sealed class SettleSupplierCreditFormViewModel
{
    [Required]
    public Guid SupplierId { get; set; }

    public string? SupplierName { get; set; }
    public decimal AvailableCredit { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_InvoiceNotFound))]
    public Guid PurchaseInvoiceId { get; set; }

    [Range(0.01, double.MaxValue, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_PaymentAmountPositive))]
    public decimal Amount { get; set; }

    [Required]
    public DateOnly SettlementDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [StringLength(SupplierCreditEntry.NotesMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength500))]
    public string? Notes { get; set; }

    public string? ReturnTo { get; set; }
    public IReadOnlyList<PurchaseInvoiceSummaryResult> EligibleInvoices { get; set; } = [];
}

public sealed class RecordSupplierRefundFormViewModel
{
    [Required]
    public Guid SupplierId { get; set; }

    public string? SupplierName { get; set; }
    public decimal AvailableCredit { get; set; }

    [Range(0.01, double.MaxValue, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_PaymentAmountPositive))]
    public decimal Amount { get; set; }

    [Required]
    public DateOnly RefundDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_PaymentMethodRequired))]
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;

    public Guid? PurchaseReturnId { get; set; }

    [StringLength(SupplierRefund.ReferenceNumberMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength100))]
    public string? ReferenceNumber { get; set; }

    [StringLength(SupplierRefund.NotesMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Purchasing_Error_MaxLength1000))]
    public string? Notes { get; set; }

    public string? ReturnTo { get; set; }
    public IReadOnlyList<PurchaseReturnSummaryResult> EligibleReturns { get; set; } = [];
}

public sealed class SupplierStatementViewModel
{
    public Guid SupplierId { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public SupplierStatementResult? Statement { get; set; }
}

public sealed class SupplierPaymentReceiptViewModel
{
    public SupplierPaymentResult? Payment { get; set; }
}
