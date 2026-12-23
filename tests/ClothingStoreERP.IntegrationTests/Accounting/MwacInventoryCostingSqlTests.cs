using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Accounting;

[Collection(Acc001SqlTestCollection.Name)]
public sealed class MwacInventoryCostingSqlTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);
    private readonly Acc001WebApplicationFactory _factory;

    public MwacInventoryCostingSqlTests(Acc001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Acc001SqlServerFact]
    public async Task AccOq09_MixedCostPurchaseReturnAndSalesCostCapturePersistCorrectlyWithAllFlagsFalse()
    {
        var (adminId, warehouseId) = await EnsureSeededAndMigratedAsync();
        var tag = Guid.NewGuid().ToString("N")[..6];

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
        var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
        var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
        var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();

        // Confirm all 3 flags remain false.
        var settings = await db.AccountingSettings.AsNoTracking().SingleAsync(s => s.Id == AccountingSettings.SingletonId);
        Assert.False(settings.IsPurchasingIntegrationActive);
        Assert.False(settings.IsSalesIntegrationActive);
        Assert.False(settings.IsInventoryIntegrationActive);

        var catId = (await catalog.CreateCategoryAsync($"MwacCat-{tag}")).Value;
        var prodId = (await catalog.CreateProductAsync(new CreateProductInput(
            $"MwacProd-{tag}", catId, null, null,
            [new CreateVariantInput($"MWAC-SKU-{tag}", 200m, null, "L", "Navy")]))).Value;
        var variantId = (await catalog.GetProductAsync(prodId)).Value!.Variants.Single().Id;
        var supId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"MwacSup-{tag}"), adminId)).Value;

        // 1. Existing stock: 10 units @ 80.00 = 800.00
        var inv1Id = (await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supId, Today, [new(variantId, 10m, 10m, 0m, 80m)]), adminId)).Value;
        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(inv1Id, adminId)).Outcome);

        // 2. New receipt: 10 units @ 100.00 gross less 100.00 discount = 900.00 net (90/unit) -> 20 units, 1,700.00 value, MWAC = 85.00
        var inv2Id = (await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supId, Today, [new(variantId, 10m, 10m, 0m, 100m)],
                DiscountType: DiscountType.FixedAmount, DiscountValue: 100m),
            adminId)).Value;
        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(inv2Id, adminId)).Outcome);

        var balAfterReceipts = await db.StockBalances.AsNoTracking()
            .SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == variantId);
        Assert.Equal(20m, balAfterReceipts.QuantityOnHand);
        Assert.Equal(1700.00m, balAfterReceipts.RemainingValue);

        // 3. Return 2 units from inv2 -> 2 x 90 = 180.00 (NOT 170.00 pooled MWAC, zero PPV).
        var inv2LineId = (await purchasing.GetInvoiceAsync(inv2Id)).Value!.Lines.Single().Id;
        var retId = (await purchasing.CreatePurchaseReturnDraftAsync(
            new CreatePurchaseReturnInput(inv2Id, Today, $"MixRet-{tag}", [new(inv2LineId, 2m)]), adminId)).Value;
        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseReturnAsync(retId, adminId)).Outcome);

        var balAfterReturn = await db.StockBalances.AsNoTracking()
            .SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == variantId);
        Assert.Equal(18m, balAfterReturn.QuantityOnHand);
        Assert.Equal(1520.00m, balAfterReturn.RemainingValue);
        Assert.Equal(84.44m, Math.Round(balAfterReturn.RemainingValue / balAfterReturn.QuantityOnHand, 2, MidpointRounding.AwayFromZero));

        // 4. Sales Issue captures CogsAmount at current pooled MWAC (NO Sales GL posting!).
        var saleRes = await sales.CompletePosSaleAsync(
            new CompletePosSaleInput(
                CustomerId: null,
                SaleType.Cash,
                Today,
                DiscountType.None,
                0m,
                [new SalesInvoiceLineInput(variantId, 2m)],
                [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 400m)]),
            adminId);
        Assert.Equal(SalesOutcome.Succeeded, saleRes.Outcome);

        var saleLine = await db.SalesInvoiceLines.AsNoTracking().SingleAsync(l => l.SalesInvoiceId == saleRes.Value);
        Assert.Equal(168.89m, saleLine.CogsAmount); // Round2(2 * (1520 / 18) = 168.8888...)
        Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == saleRes.Value));

        // 5. Sales Return restores 1 unit at original captured CogsAmount (NO Sales GL posting!).
        var srRes = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                saleRes.Value, Today, SalesReturnType.RefundOnly, $"SR-{tag}",
                [new SalesReturnLineInput(saleLine.Id, 1m)],
                CashRefundAmount: 200m, CustomerCreditAmount: 0m, BalanceReductionAmount: 0m),
            adminId);
        Assert.Equal(SalesOutcome.Succeeded, srRes.Outcome);

        var srLine = await db.SalesReturnLines.AsNoTracking().SingleAsync(l => l.SalesReturnId == srRes.Value);
        Assert.Equal(84.45m, srLine.ReversedCogsAmount); // Round2(168.89 * 1 / 2 = 84.445) AwayFromZero
        Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == srRes.Value));

        // 6. Confirm all 3 flags remain strictly false.
        var finalSettings = await db.AccountingSettings.AsNoTracking().SingleAsync(s => s.Id == AccountingSettings.SingletonId);
        Assert.False(finalSettings.IsPurchasingIntegrationActive);
        Assert.False(finalSettings.IsSalesIntegrationActive);
        Assert.False(finalSettings.IsInventoryIntegrationActive);
    }

    [Acc001SqlServerFact]
    public async Task ManualAdjustmentsOpeningBalanceStocktakeAndLegacyUncostedStockInvariantsHold()
    {
        var (adminId, warehouseId) = await EnsureSeededAndMigratedAsync();
        var tag = Guid.NewGuid().ToString("N")[..6];

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
        var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();

        var catId = (await catalog.CreateCategoryAsync($"InvCostCat-{tag}")).Value;
        var prodId = (await catalog.CreateProductAsync(new CreateProductInput(
            $"InvCostProd-{tag}", catId, null, null,
            [
                new CreateVariantInput($"IC-OB-{tag}", 100m, null, "S", "White"),
                new CreateVariantInput($"IC-ST-{tag}", 100m, null, "M", "Red"),
                new CreateVariantInput($"IC-LG-{tag}", 100m, null, "L", "Gray")
            ]))).Value;
        var variants = (await catalog.GetProductAsync(prodId)).Value!.Variants;
        var obVar = variants.Single(v => v.Sku.Contains("IC-OB")).Id;
        var stVar = variants.Single(v => v.Sku.Contains("IC-ST")).Id;
        var lgVar = variants.Single(v => v.Sku.Contains("IC-LG")).Id;

        // 1. Opening Balance with TotalValue = 500.00 for 5 units -> RemainingValue 500.00, MWAC 100.00
        var obRes = await inventory.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(obVar, 5m, TotalValue: 500m)]),
            adminId);
        Assert.Equal(InventoryOutcome.Succeeded, obRes.Outcome);

        // Manual Increase with TotalValue = 300.00 for 5 units -> 10 units, 800.00 value (MWAC 80.00).
        var incRes = await inventory.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(obVar, StockMovementDirection.Increase, 5m, "Found box", TotalValue: 300m),
            adminId);
        Assert.Equal(InventoryOutcome.Succeeded, incRes.Outcome);

        // Manual Decrease with WriteOff category -> 3 x 80 = 240.00 -> 7 units, 560.00 value.
        var decRes = await inventory.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(obVar, StockMovementDirection.Decrease, 3m, "Damaged", AdjustmentCategory: AdjustmentCategory.WriteOff),
            adminId);
        Assert.Equal(InventoryOutcome.Succeeded, decRes.Outcome);
        var decMov = await db.StockMovements.AsNoTracking().SingleAsync(m => m.Id == decRes.Value);
        Assert.Equal(AdjustmentCategory.WriteOff, decMov.AdjustmentCategory);
        Assert.Equal(240.00m, decMov.TotalCost);
        Assert.Equal(560.00m, decMov.ValueBalanceAfter);

        // Manual Decrease clearing final 7 units -> RemainingValue clears to EXACT 0.00.
        var clrRes = await inventory.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(obVar, StockMovementDirection.Decrease, 7m, "Shortage"),
            adminId);
        Assert.Equal(InventoryOutcome.Succeeded, clrRes.Outcome);
        var obBal = await db.StockBalances.AsNoTracking().SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == obVar);
        Assert.Equal(0m, obBal.QuantityOnHand);
        Assert.Equal(0.00m, obBal.RemainingValue);

        // 2. Zero-stock Stocktake Surplus requires TotalValue (blocks without it, succeeds with it).
        var stDraft = await inventory.CreateStocktakeDraftAsync(
            new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [stVar]), adminId);
        Assert.Equal(InventoryOutcome.Succeeded, stDraft.Outcome);
        Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
            new SaveStocktakeCountsInput(stDraft.Value, [new StocktakeCountLineInput(stVar, 4m, TotalValue: null)]))).Outcome);
        var missingCostPost = await inventory.PostStocktakeAsync(stDraft.Value, adminId);
        Assert.Equal(InventoryOutcome.ValidationFailed, missingCostPost.Outcome);
        Assert.Contains(missingCostPost.Errors!, e => e.Code == "CostBasisRequired");

        Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
            new SaveStocktakeCountsInput(stDraft.Value, [new StocktakeCountLineInput(stVar, 4m, TotalValue: 200m)]))).Outcome);
        Assert.Equal(InventoryOutcome.Succeeded, (await inventory.PostStocktakeAsync(stDraft.Value, adminId)).Outcome);
        var stBal = await db.StockBalances.AsNoTracking().SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == stVar);
        Assert.Equal(4m, stBal.QuantityOnHand);
        Assert.Equal(200.00m, stBal.RemainingValue);

        // 3. Zero-value stock (Qty > 0, RemainingValue = 0.00) is valid under V1 zero-cost inventory policy.
        db.StockBalances.Add(StockBalance.Create(warehouseId, prodId, lgVar, DateTimeOffset.UtcNow, initialQuantity: 5m, initialValue: 0m));
        await db.SaveChangesAsync();
        var zeroCostDec = await inventory.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(lgVar, StockMovementDirection.Decrease, 1m, "Zero-cost decrease"),
            adminId);
        Assert.Equal(InventoryOutcome.Succeeded, zeroCostDec.Outcome);
        var lgBal = await db.StockBalances.AsNoTracking().SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == lgVar);
        Assert.Equal(4m, lgBal.QuantityOnHand);
        Assert.Equal(0.00m, lgBal.RemainingValue);

        // All 3 integration flags remain false.
        var settings = await db.AccountingSettings.AsNoTracking().SingleAsync(s => s.Id == AccountingSettings.SingletonId);
        Assert.False(settings.IsPurchasingIntegrationActive);
        Assert.False(settings.IsSalesIntegrationActive);
        Assert.False(settings.IsInventoryIntegrationActive);
    }

    private async Task<(string AdminId, Guid WarehouseId)> EnsureSeededAndMigratedAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        await db.Database.MigrateAsync();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync("Admin"))
        {
            await roleManager.CreateAsync(new IdentityRole("Admin"));
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByNameAsync("acc001-mwac-admin");
        if (admin is null)
        {
            admin = new ApplicationUser { UserName = "acc001-mwac-admin", Email = "acc001-mwac-admin@test.local", IsActive = true };
            Assert.True((await userManager.CreateAsync(admin, "StrongPass123!")).Succeeded);
            await userManager.AddToRoleAsync(admin, "Admin");
        }

        var warehouse = await db.Warehouses.SingleOrDefaultAsync(w => w.IsDefault && w.IsActive);
        if (warehouse is null)
        {
            warehouse = Warehouse.Create("MAIN", "Main Warehouse", isDefault: true, isActive: true);
            db.Warehouses.Add(warehouse);
            await db.SaveChangesAsync();
        }

        var provisioner = scope.ServiceProvider.GetRequiredService<IAccountingSeedProvisioner>();
        await provisioner.ProvisionAsync(admin.Id);
        return (admin.Id, warehouse.Id);
    }
}
