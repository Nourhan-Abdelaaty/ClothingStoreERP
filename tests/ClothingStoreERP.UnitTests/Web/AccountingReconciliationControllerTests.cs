using System.Reflection;
using System.Security.Claims;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Web.Controllers;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.UnitTests.Web;

public sealed class AccountingReconciliationControllerTests
{
    private static IStringLocalizer<SharedResource> CreateLocalizer()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        return services.BuildServiceProvider().GetRequiredService<IStringLocalizer<SharedResource>>();
    }

    private static (AccountingController Controller, StubHandler Handler) CreateController(StubHandler handler)
    {
        var useCases = ProxyHelper.Create<IAccountingUseCases>(handler.Invoke);
        var sales = ProxyHelper.Create<ISalesUseCases>((_, _) => throw new NotSupportedException());
        var purchasing = ProxyHelper.Create<IPurchasingUseCases>((_, _) => throw new NotSupportedException());
        var inventory = ProxyHelper.Create<IInventoryUseCases>((_, _) => throw new NotSupportedException());
        var controller = new AccountingController(useCases, sales, purchasing, inventory, CreateLocalizer())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [
                            new Claim(ClaimTypes.NameIdentifier, "admin-1"),
                            new Claim(ClaimTypes.Role, "Admin")
                        ],
                        "Test"))
                }
            }
        };
        return (controller, handler);
    }

    [Fact]
    public async Task Reconciliation_DefaultsToToday_NotCutoverDate_AndMapsAccountIds()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var cutover = new DateOnly(2026, 1, 1);
        var arId = Guid.NewGuid();
        var invId = Guid.NewGuid();

        var handler = new StubHandler
        {
            Settings = AccountingResult<AccountingSettingsDto>.Success(new AccountingSettingsDto(
                cutover, 1, "EGP", true, true, true, DateTimeOffset.UtcNow, "admin-1")),
            Accounts = AccountingResult<IReadOnlyList<AccountDto>>.Success(
            [
                MakeAccount(arId, "1120", "Accounts Receivable", "العملاء"),
                MakeAccount(invId, "1130", "Inventory", "المخزون")
            ]),
            ReconciliationFactory = date => AccountingResult<SubledgerReconciliationResult>.Success(
                new SubledgerReconciliationResult(
                    date,
                    [
                        new SubledgerReconciliationItemDto("ACCOUNTS_RECEIVABLE", "1120", "AR", "العملاء", 500m, 500m, 0m, true, true),
                        new SubledgerReconciliationItemDto("INVENTORY", "1130", "Inventory", "المخزون", 1000m, 1000m, 0m, true, true)
                    ]))
        };

        var (controller, _) = CreateController(handler);
        var result = await controller.Reconciliation();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SubledgerReconciliationViewModel>(view.Model);
        Assert.Equal(today, handler.LastRequestedDate);
        Assert.Equal(today, model.AsOfDate);
        Assert.False(model.IsHistoricalDate);
        Assert.False(model.IsFutureDate);
        Assert.True(model.HasAvailableItems);
        Assert.False(model.HasAnyVariance);
        Assert.False(model.HasAnyInactiveIntegration);
        Assert.Equal(arId, model.AccountIdsByCode["1120"]);
        Assert.Equal(invId, model.AccountIdsByCode["1130"]);
    }

    [Fact]
    public async Task Reconciliation_HistoricalDate_SetsWarningFlag_AndDetectsVarianceAndUnavailable()
    {
        var pastDate = DateOnly.FromDateTime(DateTime.Today).AddDays(-10);
        var handler = new StubHandler
        {
            Settings = AccountingResult<AccountingSettingsDto>.Success(new AccountingSettingsDto(
                new DateOnly(2026, 1, 1), 1, "EGP", false, true, true, DateTimeOffset.UtcNow, "admin-1")),
            ReconciliationFactory = date => AccountingResult<SubledgerReconciliationResult>.Success(
                new SubledgerReconciliationResult(
                    date,
                    [
                        new SubledgerReconciliationItemDto("ACCOUNTS_RECEIVABLE", "1120", "AR", "العملاء", 500m, 450m, 50m, false, true),
                        new SubledgerReconciliationItemDto("SUPPLIER_CREDIT_RECEIVABLE", "1140", "Supplier Credit", "رصيد المورد", 0m, 0m, 0m, false, false)
                    ]))
        };

        var (controller, _) = CreateController(handler);
        var result = await controller.Reconciliation(pastDate);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SubledgerReconciliationViewModel>(view.Model);
        Assert.Equal(pastDate, handler.LastRequestedDate);
        Assert.True(model.IsHistoricalDate);
        Assert.False(model.IsFutureDate);
        Assert.True(model.HasAnyVariance);
        Assert.True(model.HasAnyUnavailableSubledger);
        Assert.True(model.HasAnyInactiveIntegration);
    }

    [Fact]
    public async Task Reconciliation_FutureDate_AndBackendFailure_AreHandledWithoutFakingZero()
    {
        var futureDate = DateOnly.FromDateTime(DateTime.Today).AddDays(5);
        var handler = new StubHandler
        {
            Settings = AccountingResult<AccountingSettingsDto>.NotFound("Accounting settings not found."),
            ReconciliationFactory = _ => AccountingResult<SubledgerReconciliationResult>.Failure(
                "ReconciliationFailed", "Could not compute reconciliation.")
        };

        var (controller, _) = CreateController(handler);
        var result = await controller.Reconciliation(futureDate);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SubledgerReconciliationViewModel>(view.Model);
        Assert.True(model.IsFutureDate);
        Assert.Null(model.Reconciliation);
        Assert.False(model.HasAvailableItems);
        Assert.True(model.HasAnyInactiveIntegration);
        Assert.False(controller.ModelState.IsValid);
    }

    [Fact]
    public async Task Reconciliation_InvalidAsOfDateQueryString_FallsBackToTodayWithNotice()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var handler = new StubHandler
        {
            ReconciliationFactory = date => AccountingResult<SubledgerReconciliationResult>.Success(
                new SubledgerReconciliationResult(date, []))
        };

        var (controller, _) = CreateController(handler);
        controller.ControllerContext.HttpContext.Request.QueryString = new QueryString("?asOfDate=not-a-date");
        controller.ModelState.AddModelError("asOfDate", "Invalid date.");

        var result = await controller.Reconciliation(null);
        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SubledgerReconciliationViewModel>(view.Model);

        Assert.True(model.InvalidDateFallbackUsed);
        Assert.Equal(today, model.AsOfDate);
        Assert.Equal(today, handler.LastRequestedDate);
        Assert.False(controller.ModelState.ContainsKey("asOfDate"));
    }

    [Fact]
    public void Reconciliation_InheritsAdminOnlyPolicy()
    {
        var authorize = typeof(AccountingController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authorize);
        Assert.Equal("AdminOnly", authorize!.Policy);
    }

    private static AccountDto MakeAccount(Guid id, string code, string nameEn, string nameAr) =>
        new(id, code, nameEn, nameAr, null, AccountType.Asset, NormalBalance.Debit, true, true, true, null, false, DateTimeOffset.UtcNow, "admin-1", null, null);

    private sealed class StubHandler
    {
        public DateOnly? LastRequestedDate { get; private set; }
        public AccountingResult<AccountingSettingsDto> Settings { get; init; } =
            AccountingResult<AccountingSettingsDto>.NotFound("Not configured.");
        public AccountingResult<IReadOnlyList<AccountDto>> Accounts { get; init; } =
            AccountingResult<IReadOnlyList<AccountDto>>.Success([]);
        public required Func<DateOnly, AccountingResult<SubledgerReconciliationResult>> ReconciliationFactory { get; init; }

        public object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
        {
            nameof(IAccountingUseCases.GetSettingsAsync) => Task.FromResult(Settings),
            nameof(IAccountingUseCases.GetAccountsAsync) => Task.FromResult(Accounts),
            nameof(IAccountingUseCases.GetSubledgerReconciliationAsync) => InvokeReconciliation((DateOnly)args![0]!),
            _ => throw new NotSupportedException($"Unexpected call: {method?.Name}")
        };

        private Task<AccountingResult<SubledgerReconciliationResult>> InvokeReconciliation(DateOnly date)
        {
            LastRequestedDate = date;
            return Task.FromResult(ReconciliationFactory(date));
        }
    }

    private static class ProxyHelper
    {
        public static T Create<T>(Func<MethodInfo?, object?[]?, object?> handler) where T : class
        {
            var proxy = DispatchProxy.Create<T, FuncProxy>();
            ((FuncProxy)(object)proxy).Handler = handler;
            return proxy;
        }
    }

    private class FuncProxy : DispatchProxy
    {
        public Func<MethodInfo?, object?[]?, object?>? Handler { get; set; }
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            Handler?.Invoke(targetMethod, args);
    }
}
