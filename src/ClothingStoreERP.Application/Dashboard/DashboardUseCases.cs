namespace ClothingStoreERP.Application.Dashboard;

public sealed class DashboardUseCases : IDashboardUseCases
{
    private readonly IDashboardStore _store;

    public DashboardUseCases(IDashboardStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    public Task<DashboardResult<DashboardSummaryResult>> GetSummaryAsync(
        DashboardCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var from = criteria.FromDate;
        var to = criteria.ToDate;

        if (from > to)
        {
            (from, to) = (to, from);
        }

        if (to.DayNumber - from.DayNumber > DashboardDefaults.MaxCustomRangeDays)
        {
            from = to.AddDays(-DashboardDefaults.MaxCustomRangeDays);
        }

        return _store.GetSummaryAsync(new DashboardCriteria(from, to), cancellationToken);
    }
}
