using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.Web.Models;

// --- Customers ---

public sealed class CustomerSearchViewModel
{
    public string? Name { get; set; }
    public bool? IsActive { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = SalesDefaults.DefaultPageSize;
    public PagedResult<CustomerResult>? Results { get; set; }
}

public sealed class CustomerFormViewModel
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Sales_Error_CustomerNameRequired")]
    [StringLength(Customer.NameMaxLength, ErrorMessage = "Sales_Error_CustomerNameTooLong")]
    public string Name { get; set; } = string.Empty;

    [Range(0, double.MaxValue, ErrorMessage = "Sales_Error_InvalidCreditLimit")]
    public decimal CreditLimit { get; set; }

    [StringLength(Customer.PhoneMaxLength)]
    public string? Phone { get; set; }

    [StringLength(Customer.EmailMaxLength)]
    [EmailAddress(ErrorMessage = "Sales_Error_InvalidEmail")]
    public string? Email { get; set; }

    [StringLength(Customer.AddressMaxLength)]
    public string? Address { get; set; }

    [StringLength(Customer.NotesMaxLength)]
    public string? Notes { get; set; }
}

public sealed class CustomerCreditLimitFormViewModel
{
    public Guid CustomerId { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "Sales_Error_InvalidCreditLimit")]
    public decimal NewCreditLimit { get; set; }
}

public sealed class CustomerDetailsViewModel
{
    public CustomerResult? Customer { get; set; }
    public CustomerCreditLimitFormViewModel CreditLimitForm { get; set; } = new();
}

// --- Shared Line & Payment Input ---

public sealed record SalesVariantOptionViewModel(
    Guid ProductVariantId,
    string ProductName,
    string Sku,
    string? Barcode,
    string? Size,
    string? Color,
    decimal SellingPrice,
    decimal QuantityOnHand);

public sealed class SalesInvoiceLineFormItem
{
    [Required]
    public Guid ProductVariantId { get; set; }

    public string? Sku { get; set; }
    public string? ProductName { get; set; }
    public string? UnitNameSnapshot { get; set; }
    public Guid? UnitOfMeasureId { get; set; }
    [Range(0, double.MaxValue, ErrorMessage = "Sales_Error_InvalidUnitPrice")]
    public decimal UnitPrice { get; set; }
    public decimal QuantityOnHand { get; set; }

    [Range(typeof(decimal), "0.001", "999999999999999.999", ParseLimitsInInvariantCulture = true, ErrorMessage = "Sales_Error_InvalidQuantity")]
    public decimal Quantity { get; set; } = 1m;

    public DiscountType LineDiscountType { get; set; } = DiscountType.None;

    [Range(0, double.MaxValue, ErrorMessage = "Sales_Error_InvalidDiscountValue")]
    public decimal LineDiscountValue { get; set; }
}

public sealed class SalesPaymentMethodLineFormItem
{
    public SalesPaymentMethod PaymentMethod { get; set; } = SalesPaymentMethod.Cash;

    [Range(typeof(decimal), "0.01", "9999999999999999.99", ParseLimitsInInvariantCulture = true, ErrorMessage = "Sales_Error_InvalidPaymentAmount")]
    public decimal Amount { get; set; }

    [StringLength(SalesPaymentMethodLine.ReferenceNumberMaxLength)]
    public string? ReferenceNumber { get; set; }
}

// --- POS ---

public sealed class PosViewModel
{
    public Guid? WarehouseId { get; set; }
    public Guid? CustomerId { get; set; }
    public SaleType SaleType { get; set; } = SaleType.Cash;
    public DateOnly InvoiceDate { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public DiscountType DiscountType { get; set; } = DiscountType.None;

    [Range(0, double.MaxValue, ErrorMessage = "Sales_Error_InvalidDiscountValue")]
    public decimal DiscountValue { get; set; }

    [StringLength(SalesInvoice.NotesMaxLength)]
    public string? Notes { get; set; }

    public List<SalesInvoiceLineFormItem> Lines { get; set; } = [];
    public List<SalesPaymentMethodLineFormItem> Payments { get; set; } = [];
    public IReadOnlyList<ClothingStoreERP.Application.Inventory.WarehouseSummaryResult> Warehouses { get; set; } = [];
    public IReadOnlyList<CustomerResult> Customers { get; set; } = [];
    public IReadOnlyList<SalesVariantOptionViewModel> VariantOptions { get; set; } = [];
    public Dictionary<Guid, IReadOnlyList<VariantUnitOptionResult>> VariantUnitsByVariantId { get; set; } = [];
    public bool VariantPickerUsesLiveSearch { get; set; }
}

// --- Sales Invoices ---

public sealed class SalesInvoiceSearchViewModel
{
    public string? InvoiceNumber { get; set; }
    public string? CustomerName { get; set; }
    public Guid? WarehouseId { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public SalesInvoiceStatus? Status { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = SalesDefaults.DefaultPageSize;
    public IReadOnlyList<ClothingStoreERP.Application.Inventory.WarehouseSummaryResult> Warehouses { get; set; } = [];
    public PagedResult<SalesInvoiceSummaryResult>? Results { get; set; }
}

public sealed class SalesInitialPaymentFormItem
{
    public SalesPaymentMethod PaymentMethod { get; set; } = SalesPaymentMethod.Cash;

    [Range(typeof(decimal), "0", "9999999999999999.99", ParseLimitsInInvariantCulture = true, ErrorMessage = "Sales_Error_InvalidPaymentAmount")]
    public decimal Amount { get; set; }

    [StringLength(SalesPaymentMethodLine.ReferenceNumberMaxLength)]
    public string? ReferenceNumber { get; set; }
}

public sealed class SalesInvoiceFormViewModel
{
    public Guid? Id { get; set; }
    public string? InvoiceNumber { get; set; }
    public Guid? WarehouseId { get; set; }
    public Guid? CustomerId { get; set; }
    public SaleType SaleType { get; set; } = SaleType.Cash;
    public DateOnly InvoiceDate { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public DiscountType DiscountType { get; set; } = DiscountType.None;

    [Range(0, double.MaxValue, ErrorMessage = "Sales_Error_InvalidDiscountValue")]
    public decimal DiscountValue { get; set; }

    [StringLength(SalesInvoice.NotesMaxLength)]
    public string? Notes { get; set; }

    [StringLength(SalesPayment.NotesMaxLength)]
    public string? PaymentNotes { get; set; }

    public List<SalesInvoiceLineFormItem> Lines { get; set; } = [];
    public List<SalesInitialPaymentFormItem> InitialPayments { get; set; } =
    [
        new SalesInitialPaymentFormItem { PaymentMethod = SalesPaymentMethod.Cash, Amount = 0m }
    ];
    public IReadOnlyList<CustomerResult> Customers { get; set; } = [];
    public IReadOnlyList<ClothingStoreERP.Application.Inventory.WarehouseSummaryResult> Warehouses { get; set; } = [];
    public IReadOnlyList<SalesVariantOptionViewModel> VariantOptions { get; set; } = [];
    public Dictionary<Guid, IReadOnlyList<VariantUnitOptionResult>> VariantUnitsByVariantId { get; set; } = [];
    public bool VariantPickerUsesLiveSearch { get; set; }
}

public sealed class SalesInvoiceDetailsViewModel
{
    public SalesInvoiceDetailResult? Invoice { get; set; }
}

public sealed class ApproveSalesInvoiceViewModel
{
    public Guid Id { get; set; }

    [StringLength(SalesPayment.NotesMaxLength)]
    public string? PaymentNotes { get; set; }

    public List<SalesInitialPaymentFormItem> InitialPayments { get; set; } = [];
}

// --- Customer Payments ---

public sealed class SalesPaymentSearchViewModel
{
    public Guid? CustomerId { get; set; }
    public Guid? SalesInvoiceId { get; set; }
    public SalesPaymentStatus? Status { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = SalesDefaults.DefaultPageSize;
    public IReadOnlyList<CustomerResult> Customers { get; set; } = [];
    public PagedResult<SalesPaymentResult>? Results { get; set; }
}

public sealed class CreateSalesPaymentViewModel
{
    public Guid? CustomerId { get; set; }

    [Required(ErrorMessage = "Sales_SelectInvoice")]
    public Guid? SalesInvoiceId { get; set; }

    public DateOnly PaymentDate { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);

    [StringLength(SalesPayment.NotesMaxLength)]
    public string? Notes { get; set; }

    public List<SalesPaymentMethodLineFormItem> MethodLines { get; set; } =
    [
        new SalesPaymentMethodLineFormItem { PaymentMethod = SalesPaymentMethod.Cash }
    ];

    public IReadOnlyList<CustomerResult> Customers { get; set; } = [];
    public IReadOnlyList<SalesInvoiceSummaryResult> EligibleInvoices { get; set; } = [];
    public SalesInvoiceDetailResult? SelectedInvoice { get; set; }
    public CustomerResult? SelectedCustomer { get; set; }
    public bool InvoiceListTruncated { get; set; }
}

public sealed class VoidSalesPaymentViewModel
{
    [Required]
    public Guid PaymentId { get; set; }

    [Required(ErrorMessage = "Sales_Error_VoidReasonRequired")]
    [StringLength(SalesPayment.VoidReasonMaxLength, ErrorMessage = "Sales_Error_VoidReasonTooLong")]
    public string Reason { get; set; } = string.Empty;

    public Guid? ReturnInvoiceId { get; set; }
}

// --- Customer Statement ---

public sealed class CustomerStatementViewModel
{
    public Guid CustomerId { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public CustomerStatementResult? Statement { get; set; }
}

// --- Sales Returns & Exchanges ---

public sealed class SalesReturnSearchViewModel
{
    public Guid? SalesInvoiceId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? WarehouseId { get; set; }
    public SalesReturnStatus? Status { get; set; }
    public SalesReturnType? ReturnType { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = SalesDefaults.DefaultPageSize;
    public IReadOnlyList<ClothingStoreERP.Application.Inventory.WarehouseSummaryResult> Warehouses { get; set; } = [];
    public IReadOnlyList<CustomerResult> Customers { get; set; } = [];
    public PagedResult<SalesReturnSummaryResult>? Results { get; set; }
}

public sealed class SalesReturnLineFormItem
{
    [Required]
    public Guid SalesInvoiceLineId { get; set; }

    public string? Sku { get; set; }
    public string? ProductName { get; set; }
    public string? UnitNameSnapshot { get; set; }
    public decimal OriginalQuantity { get; set; }
    public decimal AlreadyReturnedQuantity { get; set; }
    public decimal ReturnableQuantity { get; set; }
    public decimal EffectiveNetLineTotal { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "Sales_Error_InvalidReturnQuantity")]
    public decimal Quantity { get; set; }

    [StringLength(SalesReturnLine.NotesMaxLength)]
    public string? Notes { get; set; }
}

public sealed class CreateSalesReturnViewModel
{
    [Required(ErrorMessage = "Sales_SelectReturnInvoice")]
    public Guid? SalesInvoiceId { get; set; }

    public Guid? WarehouseId { get; set; }
    public IReadOnlyList<ClothingStoreERP.Application.Inventory.WarehouseSummaryResult> Warehouses { get; set; } = [];

    public DateOnly ReturnDate { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public SalesReturnType ReturnType { get; set; } = SalesReturnType.RefundOnly;

    [Required(ErrorMessage = "Sales_Error_ReturnReasonRequired")]
    [StringLength(SalesReturn.ReasonMaxLength, ErrorMessage = "Sales_Error_ReturnReasonTooLong")]
    public string Reason { get; set; } = string.Empty;

    [StringLength(SalesReturn.NotesMaxLength)]
    public string? Notes { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "Sales_Error_InvalidSettlementAmount")]
    public decimal CashRefundAmount { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "Sales_Error_InvalidSettlementAmount")]
    public decimal CustomerCreditAmount { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "Sales_Error_InvalidSettlementAmount")]
    public decimal BalanceReductionAmount { get; set; }

    public List<SalesReturnLineFormItem> Lines { get; set; } = [];

    // Exchange replacement items & difference payments (UD-05 / EC-01).
    public DiscountType ReplacementDiscountType { get; set; } = DiscountType.None;

    [Range(0, double.MaxValue, ErrorMessage = "Sales_Error_InvalidDiscountValue")]
    public decimal ReplacementDiscountValue { get; set; }

    public List<SalesInvoiceLineFormItem> ReplacementLines { get; set; } = [];
    public List<SalesPaymentMethodLineFormItem> ReplacementPayments { get; set; } = [];

    // Display context populated on GET and POST error reload.
    public SalesInvoiceDetailResult? Invoice { get; set; }
    public CustomerResult? Customer { get; set; }
    public IReadOnlyList<SalesInvoiceSummaryResult> EligibleInvoices { get; set; } = [];
    public bool InvoiceListTruncated { get; set; }
}

public sealed class SalesReturnDetailsViewModel
{
    public SalesReturnDetailResult? SalesReturn { get; set; }
}
