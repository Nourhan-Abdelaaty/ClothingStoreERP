using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.Application.Dashboard;

public static class DashboardDefaults
{
    public const string CurrencyCode = "EGP";
    public const int RecentActivityLimit = 8;
    public const int OutOfStockWatchlistLimit = 6;
    public const int MaxCustomRangeDays = 730;
}

public enum DashboardOutcome
{
    Succeeded,
    Failure,
    Cancelled
}

public enum DashboardPeriodPreset
{
    ThisMonth = 0,
    Today = 1,
    Last7Days = 2,
    Last30Days = 3,
    ThisYear = 4,
    Custom = 5
}

public enum DashboardTrendGranularity
{
    Daily = 0,
    Weekly = 1,
    Monthly = 2
}

public enum DashboardRecentActivityType
{
    SalesInvoice = 1,
    SalesReturn = 2,
    SalesPayment = 3,
    PurchaseInvoice = 4,
    PurchaseReturn = 5,
    SupplierPayment = 6,
    JournalEntry = 7
}

public sealed record DashboardResult<T>(
    DashboardOutcome Outcome,
    T? Value = default,
    string? ErrorCode = null)
{
    public bool Succeeded => Outcome == DashboardOutcome.Succeeded;

    public static DashboardResult<T> Success(T value) =>
        new(DashboardOutcome.Succeeded, value);

    public static DashboardResult<T> Failure(string errorCode) =>
        new(DashboardOutcome.Failure, default, errorCode);

    public static DashboardResult<T> Cancelled() =>
        new(DashboardOutcome.Cancelled);
}

public sealed record DashboardCriteria(
    DateOnly FromDate,
    DateOnly ToDate);

public sealed record DashboardDateRange(
    DateOnly FromDate,
    DateOnly ToDate,
    DashboardPeriodPreset EffectivePreset);

public sealed record DashboardSalesSummary(
    decimal GrossApprovedSales,
    decimal ApprovedReturns,
    decimal NetSales,
    int ApprovedInvoiceCount,
    int ApprovedReturnCount,
    decimal AverageOrderValue,
    decimal CashSalesTotal,
    decimal CreditSalesTotal,
    decimal TotalCollections,
    decimal CustomerCreditApplied = 0m,
    decimal CashRefunds = 0m)
{
    public decimal NetCashMovement => MoneyValidation.Round2(TotalCollections - CashRefunds);
}

public sealed record DashboardPurchasingSummary(
    decimal GrossApprovedPurchases,
    decimal ApprovedReturns,
    decimal NetPurchases,
    int ApprovedInvoiceCount,
    int ApprovedReturnCount,
    decimal TotalPaymentsOut,
    decimal SupplierCreditSettlements = 0m,
    decimal SupplierRefunds = 0m);

public sealed record DashboardBalancesSummary(
    decimal CustomerReceivables,
    int CustomersWithBalanceCount,
    decimal CustomerCreditLiability,
    decimal SupplierPayables,
    int SuppliersWithBalanceCount,
    decimal SupplierCreditAdvances);

public sealed record DashboardInventorySummary(
    decimal TotalInventoryValue,
    decimal TotalUnitsOnHand,
    int ActiveProductCount,
    int ActiveVariantCount,
    int InStockActiveVariantCount,
    int OutOfStockActiveVariantCount,
    int UncostedPositiveStockCount);

public sealed record DashboardPendingActions(
    int DraftSalesInvoices,
    int DraftPurchaseInvoices,
    int DraftPurchaseReturns,
    int DraftStocktakes,
    int DraftJournalEntries,
    int OutOfStockActiveVariants,
    int UncostedPositiveStockVariants)
{
    public int TotalCount =>
        DraftSalesInvoices
        + DraftPurchaseInvoices
        + DraftPurchaseReturns
        + DraftStocktakes
        + DraftJournalEntries
        + OutOfStockActiveVariants
        + UncostedPositiveStockVariants;
}

public sealed record DashboardTrendBucket(
    DateOnly BucketStart,
    DateOnly BucketEnd,
    decimal NetSales,
    decimal NetPurchases);

public sealed record DashboardTrendSeries(
    DashboardTrendGranularity Granularity,
    IReadOnlyList<DashboardTrendBucket> Buckets);

public sealed record DashboardPaymentMethodItem(
    SalesPaymentMethod Method,
    decimal Amount,
    decimal Percentage);

public sealed record DashboardFinancialSnapshot(
    bool HasPostedJournalEntries,
    bool IsCutoverDateSet,
    bool IsSalesIntegrationActive,
    bool IsPurchasingIntegrationActive,
    bool IsInventoryIntegrationActive,
    decimal CashAndBankBalance,
    decimal GrossProfit,
    decimal OperatingExpenses,
    decimal NetIncome,
    bool IsIncomeStatementAvailable = true)
{
    public bool AllIntegrationsActive =>
        IsSalesIntegrationActive
        && IsPurchasingIntegrationActive
        && IsInventoryIntegrationActive;
}

public sealed record DashboardRecentActivityItem(
    DashboardRecentActivityType Type,
    Guid TargetId,
    string DocumentNumber,
    string? PartyName,
    DateOnly DocumentDate,
    DateTimeOffset OccurredAtUtc,
    decimal Amount,
    string StatusKey);

public sealed record DashboardOutOfStockItem(
    Guid ProductId,
    Guid ProductVariantId,
    string ProductName,
    string Sku,
    string? Size,
    string? Color,
    decimal SellingPrice);

public sealed record DashboardSummaryResult(
    DateOnly FromDate,
    DateOnly ToDate,
    string CurrencyCode,
    DashboardSalesSummary Sales,
    DashboardPurchasingSummary Purchasing,
    DashboardBalancesSummary Balances,
    DashboardInventorySummary Inventory,
    DashboardPendingActions PendingActions,
    DashboardTrendSeries Trend,
    IReadOnlyList<DashboardPaymentMethodItem> PaymentMethods,
    DashboardFinancialSnapshot Financial,
    IReadOnlyList<DashboardRecentActivityItem> RecentActivity,
    IReadOnlyList<DashboardOutOfStockItem> OutOfStockItems);

public interface IDashboardStore
{
    Task<DashboardResult<DashboardSummaryResult>> GetSummaryAsync(
        DashboardCriteria criteria,
        CancellationToken cancellationToken);
}

public interface IDashboardUseCases
{
    Task<DashboardResult<DashboardSummaryResult>> GetSummaryAsync(
        DashboardCriteria criteria,
        CancellationToken cancellationToken = default);
}
