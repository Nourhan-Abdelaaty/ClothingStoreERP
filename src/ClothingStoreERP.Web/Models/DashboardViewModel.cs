using ClothingStoreERP.Application.Dashboard;

namespace ClothingStoreERP.Web.Models;

public sealed class DashboardViewModel
{
    public bool IsAdmin { get; init; }

    public bool LoadFailed { get; init; }

    public DashboardPeriodPreset ActivePreset { get; init; } = DashboardPeriodPreset.ThisMonth;

    public DateOnly FromDate { get; init; }

    public DateOnly ToDate { get; init; }

    public DashboardSummaryResult? Summary { get; init; }
}
