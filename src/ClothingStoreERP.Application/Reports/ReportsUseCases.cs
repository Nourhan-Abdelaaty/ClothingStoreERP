namespace ClothingStoreERP.Application.Reports;

public sealed class ReportsUseCases : IReportsUseCases
{
    private readonly IReportsStore _store;

    public ReportsUseCases(IReportsStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public Task<ReportsResult<SalesReportResult>> GetSalesReportAsync(
        SalesReportCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        if (criteria.FromDate > criteria.ToDate)
        {
            return Task.FromResult(ReportsResult<SalesReportResult>.ValidationFailed("Reports_InvalidDateRange"));
        }

        var normalizedLimit = criteria.TopProductsLimit <= 0
            ? ReportsDefaults.DefaultTopProductsLimit
            : Math.Min(criteria.TopProductsLimit, 100);

        return _store.GetSalesReportAsync(
            criteria with { TopProductsLimit = normalizedLimit },
            cancellationToken);
    }

    public Task<ReportsResult<InventoryReportResult>> GetInventoryReportAsync(
        InventoryReportCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var threshold = criteria.LowStockThreshold < 0m
            ? 0m
            : criteria.LowStockThreshold;

        var search = string.IsNullOrWhiteSpace(criteria.SearchQuery)
            ? null
            : criteria.SearchQuery.Trim();

        return _store.GetInventoryReportAsync(
            criteria with { SearchQuery = search, LowStockThreshold = threshold },
            cancellationToken);
    }

    public Task<ReportsResult<PartyBalancesResult>> GetPartyBalancesAsync(
        PartyBalancesCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        return _store.GetPartyBalancesAsync(criteria, cancellationToken);
    }
}
