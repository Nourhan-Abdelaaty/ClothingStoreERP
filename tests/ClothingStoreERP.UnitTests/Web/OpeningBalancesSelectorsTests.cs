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
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.UnitTests.Web;

public sealed class OpeningBalancesSelectorsTests
{
    private static IStringLocalizer<SharedResource> CreateLocalizer()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        return services.BuildServiceProvider().GetRequiredService<IStringLocalizer<SharedResource>>();
    }

    private static AccountingController CreateController(
        IAccountingUseCases accounting,
        ISalesUseCases sales,
        IPurchasingUseCases purchasing,
        IInventoryUseCases inventory) =>
        new(accounting, sales, purchasing, inventory, CreateLocalizer())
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

    [Fact]
    public async Task OpeningBalances_LoadsAllCustomersAndSuppliersBeyond100_AndMarksInactive()
    {
        var allCustomers = Enumerable.Range(1, 130)
            .Select(i => new CustomerResult(
                Guid.NewGuid(),
                $"Customer {i}",
                null,
                null,
                null,
                null,
                1000m,
                0m,
                1000m,
                0m,
                IsActive: i != 130,
                DateTimeOffset.UtcNow,
                "admin-1",
                null,
                null))
            .ToList();

        var supplierId = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();
        var allSuppliers = new List<SupplierResult>
        {
            new(supplierId, "Cairo Textiles", null, null, null, null, true, DateTimeOffset.UtcNow, "admin-1", null, null)
        };

        var customerPagesRequested = new List<int>();

        var accounting = Proxy.Create<IAccountingUseCases>((m, _) => m?.Name switch
        {
            nameof(IAccountingUseCases.GetSettingsAsync) => Task.FromResult(
                AccountingResult<AccountingSettingsDto>.Success(
                    new AccountingSettingsDto(new DateOnly(2026, 1, 1), 1, "EGP", false, false, false, DateTimeOffset.UtcNow, "admin-1"))),
            nameof(IAccountingUseCases.GetOpeningBalanceRecordsAsync) => Task.FromResult(
                AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>.Success(
                [
                    new OpeningBalanceRecordDto(Guid.NewGuid(), OpeningBalanceSubledgerType.Supplier, supplierId, new DateOnly(2026, 1, 1), Guid.NewGuid(), "JE-0001", 500m, DateTimeOffset.UtcNow, "admin-1"),
                    new OpeningBalanceRecordDto(Guid.NewGuid(), OpeningBalanceSubledgerType.Inventory, warehouseId, new DateOnly(2026, 1, 1), Guid.NewGuid(), "JE-0001", 1000m, DateTimeOffset.UtcNow, "admin-1")
                ])),
            nameof(IAccountingUseCases.GetAccountMappingsAsync) => Task.FromResult(
                AccountingResult<IReadOnlyList<AccountMappingDto>>.Success([])),
            nameof(IAccountingUseCases.GetAccountsAsync) => Task.FromResult(
                AccountingResult<IReadOnlyList<AccountDto>>.Success([])),
            nameof(IAccountingUseCases.GetSubledgerReconciliationAsync) => Task.FromResult(
                AccountingResult<SubledgerReconciliationResult>.Success(new SubledgerReconciliationResult(new DateOnly(2026, 1, 1), []))),
            _ => throw new NotSupportedException(m?.Name)
        });

        var sales = Proxy.Create<ISalesUseCases>((m, args) =>
        {
            if (m?.Name == nameof(ISalesUseCases.SearchCustomersAsync))
            {
                var criteria = (CustomerSearchCriteria)args![0]!;
                customerPagesRequested.Add(criteria.PageNumber);
                var items = allCustomers
                    .Skip((criteria.PageNumber - 1) * criteria.PageSize)
                    .Take(criteria.PageSize)
                    .ToList();
                return Task.FromResult(SalesResult<PagedResult<CustomerResult>>.Success(
                    new PagedResult<CustomerResult>(items, criteria.PageNumber, criteria.PageSize, allCustomers.Count)));
            }
            throw new NotSupportedException(m?.Name);
        });

        var purchasing = Proxy.Create<IPurchasingUseCases>((m, args) =>
        {
            if (m?.Name == nameof(IPurchasingUseCases.SearchSuppliersAsync))
            {
                var criteria = (SupplierSearchCriteria)args![0]!;
                return Task.FromResult(PurchasingResult<PagedResult<SupplierResult>>.Success(
                    new PagedResult<SupplierResult>(allSuppliers, criteria.PageNumber, criteria.PageSize, allSuppliers.Count)));
            }
            throw new NotSupportedException(m?.Name);
        });

        var inventory = Proxy.Create<IInventoryUseCases>((m, _) =>
        {
            if (m?.Name == nameof(IInventoryUseCases.GetDefaultWarehouseAsync))
            {
                return Task.FromResult(InventoryResult<WarehouseOptionResult?>.Success(
                    new WarehouseOptionResult(warehouseId, "MAIN", "Main Warehouse", true)));
            }
            throw new NotSupportedException(m?.Name);
        });

        var controller = CreateController(accounting, sales, purchasing, inventory);
        var result = await controller.OpeningBalances();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<OpeningBalancesViewModel>(view.Model);

        Assert.Equal([1, 2], customerPagesRequested);
        Assert.Equal(130, model.CustomerOptions.Count);
        Assert.False(model.CustomerOptions[^1].IsActive);
        Assert.Contains("Customer 130", model.CustomerOptions[^1].Label);
        Assert.Single(model.SupplierOptions);
        Assert.Single(model.WarehouseOptions);
        Assert.False(model.DefaultWarehouseMissing);
        Assert.False(model.ReferenceLookupsTruncated);
        Assert.True(model.HasExistingRecords);
        Assert.Equal("Cairo Textiles", model.ReferenceEntityDisplayNames[supplierId]);
        Assert.Equal("Main Warehouse (MAIN)", model.ReferenceEntityDisplayNames[warehouseId]);
    }

    [Fact]
    public async Task OpeningBalances_SetsDefaultWarehouseMissing_WhenNoActiveDefaultWarehouse()
    {
        var accounting = Proxy.Create<IAccountingUseCases>((m, _) => m?.Name switch
        {
            nameof(IAccountingUseCases.GetSettingsAsync) => Task.FromResult(
                AccountingResult<AccountingSettingsDto>.NotFound("Not found.")),
            nameof(IAccountingUseCases.GetOpeningBalanceRecordsAsync) => Task.FromResult(
                AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>.Success([])),
            nameof(IAccountingUseCases.GetAccountMappingsAsync) => Task.FromResult(
                AccountingResult<IReadOnlyList<AccountMappingDto>>.Success([])),
            nameof(IAccountingUseCases.GetAccountsAsync) => Task.FromResult(
                AccountingResult<IReadOnlyList<AccountDto>>.Success([])),
            nameof(IAccountingUseCases.GetSubledgerReconciliationAsync) => Task.FromResult(
                AccountingResult<SubledgerReconciliationResult>.Success(new SubledgerReconciliationResult(DateOnly.FromDateTime(DateTime.Today), []))),
            _ => throw new NotSupportedException(m?.Name)
        });

        var sales = Proxy.Create<ISalesUseCases>((_, _) => Task.FromResult(
            SalesResult<PagedResult<CustomerResult>>.Success(new PagedResult<CustomerResult>([], 1, SalesDefaults.MaxPageSize, 0))));
        var purchasing = Proxy.Create<IPurchasingUseCases>((_, _) => Task.FromResult(
            PurchasingResult<PagedResult<SupplierResult>>.Success(new PagedResult<SupplierResult>([], 1, PurchasingDefaults.MaxPageSize, 0))));
        var inventory = Proxy.Create<IInventoryUseCases>((_, _) => Task.FromResult(
            InventoryResult<WarehouseOptionResult?>.Success(null)));

        var controller = CreateController(accounting, sales, purchasing, inventory);
        var result = await controller.OpeningBalances();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<OpeningBalancesViewModel>(view.Model);

        Assert.True(model.DefaultWarehouseMissing);
        Assert.Empty(model.WarehouseOptions);
        Assert.False(model.HasExistingRecords);
    }

    public class Proxy : DispatchProxy
    {
        private Func<MethodInfo?, object?[]?, object?>? _handler;

        public static T Create<T>(Func<MethodInfo?, object?[]?, object?> handler) where T : class
        {
            var proxy = DispatchProxy.Create<T, Proxy>();
            ((Proxy)(object)proxy)._handler = handler;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            _handler?.Invoke(targetMethod, args);
    }
}
