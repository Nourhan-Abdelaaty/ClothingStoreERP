using System.Diagnostics;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Dashboard;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Navigation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClothingStoreERP.Web.Controllers;

public class HomeController : Controller
{
    private readonly IDashboardUseCases _dashboardUseCases;
    private readonly IScreenPermissionService _screenPermissions;
    private readonly TimeProvider _timeProvider;

    public HomeController(
        IDashboardUseCases dashboardUseCases,
        IScreenPermissionService screenPermissions,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(dashboardUseCases);
        ArgumentNullException.ThrowIfNull(screenPermissions);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _dashboardUseCases = dashboardUseCases;
        _screenPermissions = screenPermissions;
        _timeProvider = timeProvider;
    }

    [Authorize]
    public async Task<IActionResult> Index(
        DashboardPeriodPreset? preset = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var allowedScreens = await _screenPermissions.GetAllowedScreensAsync(User, cancellationToken);
        if (!allowedScreens.Contains(ScreenPermissions.HomeDashboard))
        {
            var firstAllowedItem = SidebarNavigation.Build(User, null, null, allowedScreens)
                .SelectMany(group => group.Items)
                .FirstOrDefault(item => !string.Equals(item.Controller, "Home", StringComparison.OrdinalIgnoreCase));

            if (firstAllowedItem is not null)
            {
                return RedirectToAction(firstAllowedItem.Action, firstAllowedItem.Controller);
            }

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
