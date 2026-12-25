using ClothingStoreERP.Application.Reports;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[Authorize(Policy = "AdminOnly")]
public sealed class ReportsController : Controller
{
    private readonly IReportsUseCases _reports;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public ReportsController(IReportsUseCases reports, IStringLocalizer<SharedResource> localizer)
    {
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
    }

    [HttpGet]
    public IActionResult Index() => RedirectToAction(nameof(SalesReport));

    [HttpGet]
    public async Task<IActionResult> SalesReport(SalesReportViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (model.FromDate == default)
        {
            model.FromDate = new DateOnly(today.Year, today.Month, 1);
        }

        if (model.ToDate == default)
        {
            model.ToDate = today;
        }

        var result = await _reports.GetSalesReportAsync(
            new SalesReportCriteria(model.FromDate, model.ToDate),
            cancellationToken);

        if (result.Succeeded && result.Value is not null)
        {
            model.Result = result.Value;
        }
        else if (!string.IsNullOrWhiteSpace(result.ErrorCode))
        {
            ModelState.AddModelError(string.Empty, _localizer[result.ErrorCode]);
        }

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> InventoryReport(InventoryReportViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.LowStockThreshold < 0m)
        {
            model.LowStockThreshold = ReportsDefaults.DefaultLowStockThreshold;
        }

        var result = await _reports.GetInventoryReportAsync(
            new InventoryReportCriteria(
                model.SearchQuery,
                model.CategoryId,
                model.StockFilter,
                model.LowStockThreshold),
            cancellationToken);

        if (result.Succeeded && result.Value is not null)
        {
            model.Result = result.Value;
        }
        else if (!string.IsNullOrWhiteSpace(result.ErrorCode))
        {
            ModelState.AddModelError(string.Empty, _localizer[result.ErrorCode]);
        }

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> PartyBalances(PartyBalancesViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        var result = await _reports.GetPartyBalancesAsync(
            new PartyBalancesCriteria(model.IncludeZeroBalances),
            cancellationToken);

        if (result.Succeeded && result.Value is not null)
        {
            model.Result = result.Value;
        }
        else if (!string.IsNullOrWhiteSpace(result.ErrorCode))
        {
            ModelState.AddModelError(string.Empty, _localizer[result.ErrorCode]);
        }

        return View(model);
    }
}
