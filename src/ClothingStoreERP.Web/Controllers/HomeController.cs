using System.Diagnostics;
using ClothingStoreERP.Application.Dashboard;
using ClothingStoreERP.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClothingStoreERP.Web.Controllers;

public class HomeController : Controller
{
    private const string AdminRole = "Admin";

    private readonly IDashboardUseCases _dashboardUseCases;
    private readonly TimeProvider _timeProvider;

    public HomeController(
        IDashboardUseCases dashboardUseCases,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(dashboardUseCases);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _dashboardUseCases = dashboardUseCases;
        _timeProvider = timeProvider;
    }

    [Authorize]
    public async Task<IActionResult> Index(
        DashboardPeriodPreset? preset = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        if (!User.IsInRole(AdminRole))
        {
            return View(new DashboardViewModel { IsAdmin = false });
        }

        var today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        var range = DashboardCalculations.ResolveDateRange(preset, today, fromDate, toDate);

        var result = await _dashboardUseCases.GetSummaryAsync(
            new DashboardCriteria(range.FromDate, range.ToDate),
            cancellationToken);

        if (!result.Succeeded || result.Value is null)
        {
            return View(new DashboardViewModel
            {
                IsAdmin = true,
                LoadFailed = true,
                ActivePreset = range.EffectivePreset,
                FromDate = range.FromDate,
                ToDate = range.ToDate
            });
        }

        return View(new DashboardViewModel
        {
            IsAdmin = true,
            ActivePreset = range.EffectivePreset,
            FromDate = range.FromDate,
            ToDate = range.ToDate,
            Summary = result.Value
        });
    }

    [Authorize]
    public IActionResult UserGuide()
    {
        return View();
    }

    [AllowAnonymous]
    public IActionResult Privacy()
    {
        return View();
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
