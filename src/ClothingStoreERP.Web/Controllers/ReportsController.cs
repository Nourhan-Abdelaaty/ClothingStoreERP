using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Reports;
using ClothingStoreERP.Web.Authentication;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[Authorize]
public sealed class ReportsController : Controller
{
    private readonly IReportsUseCases _reports;
    private readonly IScreenPermissionService _screenPermissions;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public ReportsController(
        IReportsUseCases reports,
        IScreenPermissionService screenPermissions,
        IStringLocalizer<SharedResource> localizer)
    {
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _screenPermissions = screenPermissions ?? throw new ArgumentNullException(nameof(screenPermissions));
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken = default)
    {
        var allowed = await _screenPermissions.GetAllowedScreensAsync(User, cancellationToken);
        if (allowed.Contains(ScreenPermissions.ReportsSales)) return RedirectToAction(nameof(SalesReport));
        if (allowed.Contains(ScreenPermissions.ReportsInventory)) return RedirectToAction(nameof(InventoryReport));
        if (allowed.Contains(ScreenPermissions.ReportsPartyBalances)) return RedirectToAction(nameof(PartyBalances));
        return Forbid();
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.ReportsSales)]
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
            new SalesReportCriteria(model.FromDate, model.ToDate, WarehouseId: model.WarehouseId),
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
    [HasScreenPermission(ScreenPermissions.ReportsInventory)]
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
                model.LowStockThreshold,
                model.WarehouseId),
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
    [HasScreenPermission(ScreenPermissions.ReportsPartyBalances)]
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
