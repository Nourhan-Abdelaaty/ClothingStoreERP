using ClothingStoreERP.Application.Reports;
using ClothingStoreERP.Web.Controllers;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.UnitTests.Reports;

public sealed class ReportsUseCasesTests
{
    [Fact]
    public async Task GetSalesReport_RejectsInvalidDateRange()
    {
        var store = new FakeReportsStore();
        var sut = new ReportsUseCases(store);

        var result = await sut.GetSalesReportAsync(
            new SalesReportCriteria(new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 1)));

        Assert.False(result.Succeeded);
        Assert.Equal(ReportsOutcome.ValidationFailed, result.Outcome);
        Assert.Equal("Reports_InvalidDateRange", result.ErrorCode);
        Assert.Null(store.LastSalesCriteria);
    }

    [Fact]
    public async Task GetSalesReport_ClampsTopProductsLimit()
    {
        var store = new FakeReportsStore();
        var sut = new ReportsUseCases(store);

        var result = await sut.GetSalesReportAsync(
            new SalesReportCriteria(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), TopProductsLimit: 500));

        Assert.True(result.Succeeded);
        Assert.NotNull(store.LastSalesCriteria);
        Assert.Equal(100, store.LastSalesCriteria!.TopProductsLimit);
    }

    [Fact]
    public async Task GetInventoryReport_NormalizesThresholdAndSearchQuery()
    {
        var store = new FakeReportsStore();
        var sut = new ReportsUseCases(store);

        var result = await sut.GetInventoryReportAsync(
            new InventoryReportCriteria("  jacket  ", null, InventoryStockFilter.LowStock, -5m));

        Assert.True(result.Succeeded);
        Assert.NotNull(store.LastInventoryCriteria);
        Assert.Equal("jacket", store.LastInventoryCriteria!.SearchQuery);
        Assert.Equal(0m, store.LastInventoryCriteria.LowStockThreshold);
    }

    [Fact]
    public void ReportsController_RequiresAdminOnlyPolicy()
    {
        var authorize = typeof(ReportsController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .FirstOrDefault();

        Assert.NotNull(authorize);

        foreach (var actionName in new[] { "Index", "SalesReport", "InventoryReport", "PartyBalances" })
        {
            var method = typeof(ReportsController).GetMethod(actionName);
            Assert.NotNull(method);
            Assert.NotNull(method!.GetCustomAttributes(typeof(HttpGetAttribute), inherit: false).FirstOrDefault());
            if (actionName != "Index")
            {
                Assert.NotNull(method.GetCustomAttributes(typeof(ClothingStoreERP.Web.Authentication.HasScreenPermissionAttribute), inherit: false).FirstOrDefault());
            }
        }
    }

    [Fact]
    public async Task ReportsController_ReturnsPopulatedViewModels()
    {
        var useCases = new ReportsUseCases(new FakeReportsStore());
        var controller = new ReportsController(useCases, new AllowAllScreenPermissionService(), new PassthroughLocalizer());

        var indexRedirect = Assert.IsType<RedirectToActionResult>(await controller.Index());
        Assert.Equal("SalesReport", indexRedirect.ActionName);

        var salesResult = Assert.IsType<ViewResult>(await controller.SalesReport(new SalesReportViewModel()));
        Assert.NotNull(Assert.IsType<SalesReportViewModel>(salesResult.Model).Result);

        var invResult = Assert.IsType<ViewResult>(await controller.InventoryReport(new InventoryReportViewModel()));
        Assert.NotNull(Assert.IsType<InventoryReportViewModel>(invResult.Model).Result);

        var partyResult = Assert.IsType<ViewResult>(await controller.PartyBalances(new PartyBalancesViewModel()));
        Assert.NotNull(Assert.IsType<PartyBalancesViewModel>(partyResult.Model).Result);
    }

    private sealed class AllowAllScreenPermissionService : ClothingStoreERP.Application.Authentication.IScreenPermissionService
    {
        public Task<IReadOnlySet<string>> GetAllowedScreensAsync(System.Security.Claims.ClaimsPrincipal? user, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(ClothingStoreERP.Application.Authentication.ScreenPermissionCatalog.AllKeys, StringComparer.Ordinal));

        public Task<bool> HasScreenAsync(System.Security.Claims.ClaimsPrincipal? user, string screenKey, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<bool> HasAnyScreenAsync(System.Security.Claims.ClaimsPrincipal? user, IReadOnlyList<string> screenKeys, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public void InvalidateCache() { }
    }

    private sealed class FakeReportsStore : IReportsStore
    {
        public SalesReportCriteria? LastSalesCriteria { get; private set; }
        public InventoryReportCriteria? LastInventoryCriteria { get; private set; }

        public Task<ReportsResult<SalesReportResult>> GetSalesReportAsync(
            SalesReportCriteria criteria,
            CancellationToken cancellationToken = default)
        {
            LastSalesCriteria = criteria;
            return Task.FromResult(ReportsResult<SalesReportResult>.Success(
                new SalesReportResult(criteria.FromDate, criteria.ToDate, 0m, 0m, 0m, 0m, 0, 0, 0m, 0m, 0m, 0m, [], [])));
        }

        public Task<ReportsResult<InventoryReportResult>> GetInventoryReportAsync(
            InventoryReportCriteria criteria,
            CancellationToken cancellationToken = default)
        {
            LastInventoryCriteria = criteria;
            return Task.FromResult(ReportsResult<InventoryReportResult>.Success(
                new InventoryReportResult(criteria.LowStockThreshold, 0, 0m, 0m, 0, 0, [], [])));
        }

        public Task<ReportsResult<PartyBalancesResult>> GetPartyBalancesAsync(
            PartyBalancesCriteria criteria,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(ReportsResult<PartyBalancesResult>.Success(
                new PartyBalancesResult(0m, 0m, 0m, 0m, [], [])));
    }

    private sealed class PassthroughLocalizer : IStringLocalizer<SharedResource>
    {
        public LocalizedString this[string name] => new(name, name, resourceNotFound: false);
        public LocalizedString this[string name, params object[] arguments] =>
            new(name, string.Format(name, arguments), resourceNotFound: false);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
