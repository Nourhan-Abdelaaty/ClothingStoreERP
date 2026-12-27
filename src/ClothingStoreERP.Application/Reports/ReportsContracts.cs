using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.Application.Reports;

public static class ReportsDefaults
{
    public const string CurrencyCode = "EGP";
    public const int DefaultTopProductsLimit = 25;
    public const int DefaultLowStockThreshold = 5;
}

public enum ReportsOutcome
{
    Succeeded,
    ValidationFailed,
    Failure,
    Cancelled
}

public sealed record ReportsResult<T>(
    ReportsOutcome Outcome,
    T? Value = default,
    string? ErrorCode = null)
{
    public bool Succeeded => Outcome == ReportsOutcome.Succeeded;

    public static ReportsResult<T> Success(T value) =>
        new(ReportsOutcome.Succeeded, value);

    public static ReportsResult<T> ValidationFailed(string errorCode) =>
        new(ReportsOutcome.ValidationFailed, default, errorCode);

    public static ReportsResult<T> Failure(string errorCode) =>
        new(ReportsOutcome.Failure, default, errorCode);

    public static ReportsResult<T> Cancelled() =>
        new(ReportsOutcome.Cancelled);
}

// --- 1. Sales Summary & Top Products Report ---

public sealed record ReportsWarehouseOption(
    Guid Id,
    string Code,
    string Name);

public sealed record SalesReportCriteria(
    DateOnly FromDate,
    DateOnly ToDate,
    int TopProductsLimit = ReportsDefaults.DefaultTopProductsLimit,
    Guid? WarehouseId = null);

public sealed record SalesReportPaymentMethodRow(
    SalesPaymentMethod PaymentMethod,
    int PaymentCount,
    decimal TotalAmount);

public sealed record SalesReportProductRow(
    Guid ProductId,
    Guid ProductVariantId,
    string ProductName,
    string Sku,
    decimal QuantitySold,
    decimal GrossRevenue,
    decimal Discounts,
    decimal NetRevenue,
    decimal CogsTotal,
    decimal EstimatedProfit,
    string? BaseUnitName = null);

public sealed record SalesReportResult(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal GrossSales,
    decimal SalesDiscounts,
    decimal SalesReturns,
    decimal NetSales,
    int InvoiceCount,
    int ReturnCount,
    decimal AverageOrderValue,
    decimal TotalCollections,
    decimal TotalCogs,
    decimal EstimatedGrossProfit,
    IReadOnlyList<SalesReportPaymentMethodRow> PaymentMethods,
    IReadOnlyList<SalesReportProductRow> TopProducts,
    IReadOnlyList<ReportsWarehouseOption>? Warehouses = null,
    Guid? SelectedWarehouseId = null);

// --- 2. Inventory Valuation & Low Stock Report ---

public enum InventoryStockFilter
{
    All = 0,
    LowStock = 1,
    OutOfStock = 2,
    InStock = 3
}

public sealed record InventoryReportCriteria(
    string? SearchQuery = null,
    Guid? CategoryId = null,
    InventoryStockFilter StockFilter = InventoryStockFilter.All,
    decimal LowStockThreshold = ReportsDefaults.DefaultLowStockThreshold,
    Guid? WarehouseId = null);

public sealed record InventoryReportCategoryOption(
    Guid Id,
    string Name,
    Guid? ParentCategoryId = null,
    string? FullPath = null)
{
    public string DisplayPath => string.IsNullOrWhiteSpace(FullPath) ? Name : FullPath;
}

public sealed record InventoryReportRow(
    Guid ProductId,
    Guid ProductVariantId,
    string ProductName,
    string Sku,
    string? CategoryName,
    string? Size,
    string? Color,
    decimal QuantityOnHand,
    decimal AverageUnitCost,
    decimal TotalValue,
    decimal SellingPrice,
    bool IsOutOfStock,
    bool IsLowStock,
    string? BaseUnitName = null,
    string? CategoryPath = null)
{
    public string? CategoryDisplayPath => string.IsNullOrWhiteSpace(CategoryPath) ? CategoryName : CategoryPath;
}

public sealed record InventoryReportResult(
    decimal LowStockThreshold,
    int TotalVariants,
    decimal TotalUnitsOnHand,
    decimal TotalInventoryValue,
    int OutOfStockCount,
    int LowStockCount,
    IReadOnlyList<InventoryReportCategoryOption> Categories,
    IReadOnlyList<InventoryReportRow> Rows,
    IReadOnlyList<ReportsWarehouseOption>? Warehouses = null,
    Guid? SelectedWarehouseId = null);

// --- 3. Customer & Supplier Balances Report ---

public sealed record PartyBalancesCriteria(
    bool IncludeZeroBalances = false);

public sealed record CustomerBalanceRow(
    Guid CustomerId,
    string Name,
    string? PhoneNumber,
    decimal ReceivableBalance,
    decimal CreditBalance);

public sealed record SupplierBalanceRow(
    Guid SupplierId,
    string Name,
    string? PhoneNumber,
    decimal PayableBalance,
    decimal CreditBalance);

public sealed record PartyBalancesResult(
    decimal TotalCustomerReceivables,
    decimal TotalCustomerCredits,
    decimal TotalSupplierPayables,
    decimal TotalSupplierCredits,
    IReadOnlyList<CustomerBalanceRow> Customers,
    IReadOnlyList<SupplierBalanceRow> Suppliers);

public interface IReportsStore
{
    Task<ReportsResult<SalesReportResult>> GetSalesReportAsync(
        SalesReportCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<ReportsResult<InventoryReportResult>> GetInventoryReportAsync(
        InventoryReportCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<ReportsResult<PartyBalancesResult>> GetPartyBalancesAsync(
        PartyBalancesCriteria criteria,
        CancellationToken cancellationToken = default);
}

public interface IReportsUseCases
{
    Task<ReportsResult<SalesReportResult>> GetSalesReportAsync(
        SalesReportCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<ReportsResult<InventoryReportResult>> GetInventoryReportAsync(
        InventoryReportCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<ReportsResult<PartyBalancesResult>> GetPartyBalancesAsync(
        PartyBalancesCriteria criteria,
        CancellationToken cancellationToken = default);
}
