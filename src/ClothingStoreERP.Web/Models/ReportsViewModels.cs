using ClothingStoreERP.Application.Reports;

namespace ClothingStoreERP.Web.Models;

public sealed class SalesReportViewModel
{
    public DateOnly FromDate { get; set; }

    public DateOnly ToDate { get; set; }

    public Guid? WarehouseId { get; set; }

    public SalesReportResult? Result { get; set; }
}

public sealed class InventoryReportViewModel
{
    public string? SearchQuery { get; set; }

    public Guid? CategoryId { get; set; }

    public Guid? WarehouseId { get; set; }

    public InventoryStockFilter StockFilter { get; set; } = InventoryStockFilter.All;

    public decimal LowStockThreshold { get; set; } = ReportsDefaults.DefaultLowStockThreshold;

    public InventoryReportResult? Result { get; set; }
}

public sealed class PartyBalancesViewModel
{
    public bool IncludeZeroBalances { get; set; }

    public PartyBalancesResult? Result { get; set; }
}
