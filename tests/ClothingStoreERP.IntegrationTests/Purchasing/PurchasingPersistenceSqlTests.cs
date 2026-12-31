using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Purchasing;

[Collection(Pur001SqlTestCollection.Name)]
public sealed class PurchasingPersistenceSqlTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);
    private readonly Pur001WebApplicationFactory _factory;

    public PurchasingPersistenceSqlTests(Pur001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Pur001SqlServerFact]
    public async Task SupplierUniqueness_EnforcesCaseInsensitiveTrimmedNamePreservingInternalWhitespace()
    {
        var fixture = await PrepareFixtureAsync();
        using var scope = _factory.Services.CreateScope();
        var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();

        var first = await purchasing.CreateSupplierAsync(
            new CreateSupplierInput($"  Al  Nour  {fixture.Suffix}  ", "01000000000", "a@example.com"),
            fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, first.Outcome);

        var loaded = await purchasing.GetSupplierAsync(first.Value);
        Assert.Equal(PurchasingOutcome.Succeeded, loaded.Outcome);
        Assert.Equal($"Al  Nour  {fixture.Suffix}", loaded.Value!.Name);

        // Case-insensitive duplicate with different outer spaces => Conflict
        var dup = await purchasing.CreateSupplierAsync(
            new CreateSupplierInput($"al  nour  {fixture.Suffix.ToLowerInvariant()}"),
            fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Conflict, dup.Outcome);
        Assert.Contains(dup.Errors!, e => e.Code == "DuplicateSupplierName");

        // Arabic case/trim uniqueness
        var arName = $"مورد  النور  {fixture.Suffix}";
        var arFirst = await purchasing.CreateSupplierAsync(new CreateSupplierInput($"  {arName}  "), fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, arFirst.Outcome);
        var arDup = await purchasing.CreateSupplierAsync(new CreateSupplierInput(arName), fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Conflict, arDup.Outcome);

        // Deactivate and verify no hard delete
        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.DeactivateSupplierAsync(first.Value, fixture.AdminUserId)).Outcome);
        var afterDeactivate = await purchasing.GetSupplierAsync(first.Value);
        Assert.False(afterDeactivate.Value!.IsActive);
    }

    [Pur001SqlServerFact]
    public async Task PurchaseInvoice_TwoNumbers_OptionalSupplierNumberUniquePerSupplierAndReusableAfterCancel()
    {
        var fixture = await PrepareFixtureAsync();
        using var scope = _factory.Services.CreateScope();
        var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();

        var supplierA = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"SupA-{fixture.Suffix}"), fixture.AdminUserId)).Value;
        var supplierB = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"SupB-{fixture.Suffix}"), fixture.AdminUserId)).Value;
        var supInvNum = $"INV-{fixture.Suffix}";
        var line = new PurchaseInvoiceLineInput(fixture.VariantAId, 2m, 2m, 0m, 100m);

        // Optional null allowed twice for same supplier
        var noNum1 = await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierA, Today, [line], SupplierInvoiceNumber: null), fixture.AdminUserId);
        var noNum2 = await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierA, Today, [line], SupplierInvoiceNumber: "   "), fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, noNum1.Outcome);
        Assert.Equal(PurchasingOutcome.Succeeded, noNum2.Outcome);

        // First with SupplierInvoiceNumber
        var first = await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierA, Today, [line], SupplierInvoiceNumber: $"  {supInvNum}  "),
            fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, first.Outcome);

        var detail = (await purchasing.GetInvoiceAsync(first.Value)).Value!;
        Assert.StartsWith("PINV-", detail.InvoiceNumber);
        Assert.Equal(supInvNum, detail.SupplierInvoiceNumber);

        // Duplicate for same supplier => Conflict
        var dupSame = await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierA, Today, [line], SupplierInvoiceNumber: supInvNum.ToLowerInvariant()),
            fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Conflict, dupSame.Outcome);
        Assert.Contains(dupSame.Errors!, e => e.Code == "DuplicateSupplierInvoiceNumber");

        // Same SupplierInvoiceNumber for different supplier => Allowed
        var otherSupplier = await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierB, Today, [line], SupplierInvoiceNumber: supInvNum),
            fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, otherSupplier.Outcome);

        // Cancel first draft => reuse allowed for supplierA
        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.CancelPurchaseInvoiceAsync(first.Value, fixture.AdminUserId)).Outcome);
        var reused = await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(supplierA, Today, [line], SupplierInvoiceNumber: supInvNum),
            fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, reused.Outcome);
    }

    [Pur001SqlServerFact]
    public async Task PurchaseInvoice_Approval_IncreasesStockByAcceptedQuantityOnlyAndPreventsDuplicatePosting()
    {
        var fixture = await PrepareFixtureAsync();
        using var scope = _factory.Services.CreateScope();
        var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var supplierId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"RecvSup-{fixture.Suffix}"), fixture.AdminUserId)).Value;

        // Quantity 10.500, Accepted 7.250, Rejected 3.250, Price 100.00 => Payable = 725.00
        var invoiceId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                Today,
                [new PurchaseInvoiceLineInput(fixture.VariantAId, 10.500m, 7.250m, 3.250m, 100.00m, "Damaged cartons")]),
            fixture.AdminUserId)).Value;

        var draftDetail = (await purchasing.GetInvoiceAsync(invoiceId)).Value!;
        Assert.Equal(725.00m, draftDetail.FinalTotal);
        Assert.Equal(PurchaseInvoiceStatus.Draft, draftDetail.Status);

        // Before approval, zero stock movement for this invoice
        Assert.False(await db.StockMovements.AnyAsync(m => m.PurchaseInvoiceId == invoiceId));

        // Approve invoice
        var approveResult = await purchasing.ApprovePurchaseInvoiceAsync(invoiceId, fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, approveResult.Outcome);

        var balance = await db.StockBalances.AsNoTracking()
            .SingleAsync(b => b.WarehouseId == fixture.WarehouseId && b.ProductVariantId == fixture.VariantAId);
        Assert.Equal(7.250m, balance.QuantityOnHand);

        var movements = await db.StockMovements.AsNoTracking()
            .Where(m => m.PurchaseInvoiceId == invoiceId)
            .ToListAsync();
        var movement = Assert.Single(movements);
        Assert.Equal(StockMovementType.PurchaseReceipt, movement.MovementType);
        Assert.Equal(StockMovementDirection.Increase, movement.Direction);
        Assert.Equal(StockMovementSource.PurchaseInvoice, movement.SourceType);
        Assert.Equal(7.250m, movement.Quantity);
        Assert.Equal(7.250m, movement.BalanceAfter);

        // Duplicate approval rejected; stock unchanged
        var secondApprove = await purchasing.ApprovePurchaseInvoiceAsync(invoiceId, fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Conflict, secondApprove.Outcome);

        var balanceAfterDup = await db.StockBalances.AsNoTracking()
            .SingleAsync(b => b.WarehouseId == fixture.WarehouseId && b.ProductVariantId == fixture.VariantAId);
        Assert.Equal(7.250m, balanceAfterDup.QuantityOnHand);
    }

    [Pur001SqlServerFact]
    public async Task PaymentsVoidAndReturns_MaintainExactBalancesAndPreventNegativeStock()
    {
        var fixture = await PrepareFixtureAsync();
        using var scope = _factory.Services.CreateScope();
        var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var supplierId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"FinSup-{fixture.Suffix}"), fixture.AdminUserId)).Value;

        // Accepted 10 * 100 = 1000.00
        var invoiceId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                Today,
                [new PurchaseInvoiceLineInput(fixture.VariantAId, 10m, 10m, 0m, 100m)]),
            fixture.AdminUserId)).Value;

        // Payment before approval rejected
        var beforeApprove = await purchasing.RecordSupplierPaymentAsync(
            new RecordSupplierPaymentInput(invoiceId, 100m, Today, PaymentMethod.Cash),
            fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.ValidationFailed, beforeApprove.Outcome);
        Assert.Contains(beforeApprove.Errors!, e => e.Code == "InvoiceNotApproved");

        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(invoiceId, fixture.AdminUserId)).Outcome);

        var invoiceDetail = (await purchasing.GetInvoiceAsync(invoiceId)).Value!;
        var lineId = invoiceDetail.Lines.Single().Id;

        // Partial payments: 400 + 600 = 1000
        var p1 = await purchasing.RecordSupplierPaymentAsync(
            new RecordSupplierPaymentInput(invoiceId, 400m, Today, PaymentMethod.Cash), fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, p1.Outcome);

        var p2 = await purchasing.RecordSupplierPaymentAsync(
            new RecordSupplierPaymentInput(invoiceId, 600m, Today, PaymentMethod.BankTransfer), fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, p2.Outcome);

        // Overpayment rejected
        var pOver = await purchasing.RecordSupplierPaymentAsync(
            new RecordSupplierPaymentInput(invoiceId, 0.01m, Today, PaymentMethod.VodafoneCash), fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.ValidationFailed, pOver.Outcome);
        Assert.Contains(pOver.Errors!, e => e.Code == "PaymentExceedsOutstanding");

        // Return 2 units (200) after full payment => informational credit due = 200, stock = 8
        var ret1 = await purchasing.CreatePurchaseReturnDraftAsync(
            new CreatePurchaseReturnInput(invoiceId, Today, "Damaged", [new PurchaseReturnLineInput(lineId, 2m)]),
            fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, ret1.Outcome);
        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseReturnAsync(ret1.Value, fixture.AdminUserId)).Outcome);

        var afterReturn = (await purchasing.GetInvoiceAsync(invoiceId)).Value!;
        Assert.Equal(200m, afterReturn.TotalReturned);
        Assert.Equal(1000m, afterReturn.TotalPaid);
        Assert.Equal(0m, afterReturn.RemainingBalance);
        Assert.Equal(200m, afterReturn.CreditDueInformational);

        var retMovement = await db.StockMovements.AsNoTracking()
            .SingleAsync(m => m.PurchaseReturnId == ret1.Value);
        Assert.Equal(StockMovementType.PurchaseReturn, retMovement.MovementType);
        Assert.Equal(StockMovementDirection.Decrease, retMovement.Direction);
        Assert.Equal(StockMovementSource.PurchaseReturn, retMovement.SourceType);
        Assert.Equal(2m, retMovement.Quantity);
        Assert.Equal(8m, retMovement.BalanceAfter);

        // Void p1 (400) => TotalPaid = 600, TotalReturned = 200, RemainingBalance = 200, CreditDue = 0
        Assert.Equal(PurchasingOutcome.Succeeded,
            (await purchasing.VoidSupplierPaymentAsync(new VoidSupplierPaymentInput(p1.Value, "Entered twice"), fixture.AdminUserId)).Outcome);

        var afterVoid = (await purchasing.GetInvoiceAsync(invoiceId)).Value!;
        Assert.Equal(600m, afterVoid.TotalPaid);
        Assert.Equal(200m, afterVoid.RemainingBalance);
        Assert.Equal(0m, afterVoid.CreditDueInformational);

        // Reduce stock artificially below returnable quantity to verify negative-stock prevention rollback
        var bal = await db.StockBalances.SingleAsync(b => b.WarehouseId == fixture.WarehouseId && b.ProductVariantId == fixture.VariantAId);
        bal.ApplyMovement(StockMovementDirection.Decrease, 7m, DateTimeOffset.UtcNow); // stock now 1, returnable is 8
        await db.SaveChangesAsync();

        var retTooBig = await purchasing.CreatePurchaseReturnDraftAsync(
            new CreatePurchaseReturnInput(invoiceId, Today, "Stock check", [new PurchaseReturnLineInput(lineId, 3m)]),
            fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Succeeded, retTooBig.Outcome);

        var approveTooBig = await purchasing.ApprovePurchaseReturnAsync(retTooBig.Value, fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.InsufficientStock, approveTooBig.Outcome);

        var stockAfterReject = await db.StockBalances.AsNoTracking()
            .SingleAsync(b => b.WarehouseId == fixture.WarehouseId && b.ProductVariantId == fixture.VariantAId);
        Assert.Equal(1m, stockAfterReject.QuantityOnHand);

        var returnStillDraft = (await purchasing.GetReturnAsync(retTooBig.Value)).Value!;
        Assert.Equal(PurchaseReturnStatus.Draft, returnStillDraft.Status);
    }

    [Pur001SqlServerFact]
    public async Task InitialPayment_PersistsOnDraftAndCreatesSingleSupplierPaymentOnApproval()
    {
        var fixture = await PrepareFixtureAsync();
        using var scope = _factory.Services.CreateScope();
        var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var supplierId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"InitPaySup-{fixture.Suffix}"), fixture.AdminUserId)).Value;
        var invoiceDate = new DateOnly(2026, 12, 18);

        // 1. BankTransfer with optional ReferenceNumber (trimmed, internal spaces preserved)
        var btId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                invoiceDate,
                [new PurchaseInvoiceLineInput(fixture.VariantAId, 10m, 10m, 0m, 100m)],
                DiscountType: DiscountType.None,
                DiscountValue: 0m,
                InitialPaidAmount: 400m,
                InitialPaymentMethod: PaymentMethod.BankTransfer,
                InitialPaymentReferenceNumber: "  BT  2026-01  "),
            fixture.AdminUserId)).Value;

        var btDraft = (await purchasing.GetInvoiceAsync(btId)).Value!;
        Assert.Equal(400m, btDraft.InitialPaidAmount);
        Assert.Equal(PaymentMethod.BankTransfer, btDraft.InitialPaymentMethod);
        Assert.Equal("BT  2026-01", btDraft.InitialPaymentReferenceNumber);
        Assert.False(await db.SupplierPayments.AnyAsync(p => p.PurchaseInvoiceId == btId));

        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(btId, fixture.AdminUserId)).Outcome);
        var btPayment = Assert.Single(await db.SupplierPayments.AsNoTracking().Where(p => p.PurchaseInvoiceId == btId).ToListAsync());
        Assert.Equal(400m, btPayment.Amount);
        Assert.Equal(PaymentMethod.BankTransfer, btPayment.PaymentMethod);
        Assert.Equal(invoiceDate, btPayment.PaymentDate);
        Assert.Equal("BT  2026-01", btPayment.ReferenceNumber);

        // 2. VodafoneCash with ReferenceNumber
        var vfId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                invoiceDate,
                [new PurchaseInvoiceLineInput(fixture.VariantAId, 5m, 5m, 0m, 100m)],
                InitialPaidAmount: 500m,
                InitialPaymentMethod: PaymentMethod.VodafoneCash,
                InitialPaymentReferenceNumber: "VF-777"),
            fixture.AdminUserId)).Value;

        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(vfId, fixture.AdminUserId)).Outcome);
        var vfPayment = Assert.Single(await db.SupplierPayments.AsNoTracking().Where(p => p.PurchaseInvoiceId == vfId).ToListAsync());
        Assert.Equal(500m, vfPayment.Amount);
        Assert.Equal(PaymentMethod.VodafoneCash, vfPayment.PaymentMethod);
        Assert.Equal(invoiceDate, vfPayment.PaymentDate);
        Assert.Equal("VF-777", vfPayment.ReferenceNumber);

        // 3. Cash does not retain a ReferenceNumber
        var cashId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                invoiceDate,
                [new PurchaseInvoiceLineInput(fixture.VariantAId, 4m, 4m, 0m, 50m)],
                InitialPaidAmount: 100m,
                InitialPaymentMethod: PaymentMethod.Cash,
                InitialPaymentReferenceNumber: "SHOULD-CLEAR"),
            fixture.AdminUserId)).Value;

        var cashDraft = (await purchasing.GetInvoiceAsync(cashId)).Value!;
        Assert.Null(cashDraft.InitialPaymentReferenceNumber);

        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(cashId, fixture.AdminUserId)).Outcome);
        var cashPayment = Assert.Single(await db.SupplierPayments.AsNoTracking().Where(p => p.PurchaseInvoiceId == cashId).ToListAsync());
        Assert.Equal(PaymentMethod.Cash, cashPayment.PaymentMethod);
        Assert.Null(cashPayment.ReferenceNumber);

        // 4. Zero initial payment creates no SupplierPayment
        var zeroId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                invoiceDate,
                [new PurchaseInvoiceLineInput(fixture.VariantAId, 2m, 2m, 0m, 100m)],
                InitialPaidAmount: 0m,
                InitialPaymentMethod: null),
            fixture.AdminUserId)).Value;

        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(zeroId, fixture.AdminUserId)).Outcome);
        Assert.False(await db.SupplierPayments.AsNoTracking().AnyAsync(p => p.PurchaseInvoiceId == zeroId));
    }

    [Pur001SqlServerFact]
    public async Task CancelledInvoice_DoesNotAffectStockOrCreatePayments()
    {
        var fixture = await PrepareFixtureAsync();
        using var scope = _factory.Services.CreateScope();
        var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var supplierId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"CancelSup-{fixture.Suffix}"), fixture.AdminUserId)).Value;
        var invoiceId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                Today,
                [new PurchaseInvoiceLineInput(fixture.VariantAId, 5m, 5m, 0m, 100m)],
                InitialPaidAmount: 100m,
                InitialPaymentMethod: PaymentMethod.Cash),
            fixture.AdminUserId)).Value;

        Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.CancelPurchaseInvoiceAsync(invoiceId, fixture.AdminUserId)).Outcome);
        Assert.False(await db.StockMovements.AsNoTracking().AnyAsync(m => m.PurchaseInvoiceId == invoiceId));
        Assert.False(await db.StockBalances.AsNoTracking().AnyAsync(b => b.WarehouseId == fixture.WarehouseId && b.ProductVariantId == fixture.VariantAId));
        Assert.False(await db.SupplierPayments.AsNoTracking().AnyAsync(p => p.PurchaseInvoiceId == invoiceId));
    }

    [Pur001SqlServerFact]
    public async Task ApprovePurchaseInvoice_RollsBackStockAndStatusWhenInitialPaymentFails()
    {
        var fixture = await PrepareFixtureAsync();
        using var scope = _factory.Services.CreateScope();
        var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var supplierId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"RollbackSup-{fixture.Suffix}"), fixture.AdminUserId)).Value;
        var invoiceId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
            new CreatePurchaseInvoiceInput(
                supplierId,
                Today,
                [new PurchaseInvoiceLineInput(fixture.VariantAId, 5m, 5m, 0m, 100m)],
                InitialPaidAmount: 200m,
                InitialPaymentMethod: PaymentMethod.Cash),
            fixture.AdminUserId)).Value;

        // Controlled fault injection: pre-insert a SupplierPayment so initial payment creation fails inside ApprovePurchaseInvoiceAsync.
        var conflictingPaymentId = Guid.NewGuid();
        var conflictingPayment = SupplierPayment.Create(
            conflictingPaymentId,
            SupplierPayment.GeneratePaymentNumber(conflictingPaymentId, DateTimeOffset.UtcNow),
            invoiceId,
            supplierId,
            50m,
            Today,
            PaymentMethod.Cash,
            DateTimeOffset.UtcNow,
            fixture.AdminUserId);
        db.SupplierPayments.Add(conflictingPayment);
        await db.SaveChangesAsync();

        var result = await purchasing.ApprovePurchaseInvoiceAsync(invoiceId, fixture.AdminUserId);
        Assert.Equal(PurchasingOutcome.Conflict, result.Outcome);
        Assert.Contains(result.Errors!, e => e.Code == "DuplicateInitialPayment");

        // Verify full rollback: invoice remains Draft, zero StockMovements, zero StockBalance created, only the pre-injected payment exists.
        db.ChangeTracker.Clear();
        var reloaded = await db.PurchaseInvoices.AsNoTracking().SingleAsync(i => i.Id == invoiceId);
        Assert.Equal(PurchaseInvoiceStatus.Draft, reloaded.Status);
        Assert.False(await db.StockMovements.AsNoTracking().AnyAsync(m => m.PurchaseInvoiceId == invoiceId));
        Assert.False(await db.StockBalances.AsNoTracking().AnyAsync(b => b.WarehouseId == fixture.WarehouseId && b.ProductVariantId == fixture.VariantAId));
        Assert.Equal(1, await db.SupplierPayments.AsNoTracking().CountAsync(p => p.PurchaseInvoiceId == invoiceId));
    }

    private sealed record TestFixture(
        string Suffix,
        string AdminUserId,
        Guid WarehouseId,
        Guid ProductId,
        Guid VariantAId);

    private async Task<TestFixture> PrepareFixtureAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Pur001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        await db.Database.MigrateAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync("Admin"))
        {
            await roleManager.CreateAsync(new IdentityRole("Admin"));
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var adminUser = new ApplicationUser
        {
            UserName = $"pur-admin-{suffix}",
            Email = $"pur-admin-{suffix}@test.local",
            IsActive = true
        };
        var createUser = await userManager.CreateAsync(adminUser, "StrongPass123!");
        Assert.True(createUser.Succeeded);
        await userManager.AddToRoleAsync(adminUser, "Admin");

        var warehouse = await db.Warehouses.SingleOrDefaultAsync(w => w.IsDefault && w.IsActive);
        if (warehouse is null)
        {
            warehouse = Warehouse.Create("MAIN", "Main Warehouse", isDefault: true, isActive: true);
            db.Warehouses.Add(warehouse);
            await db.SaveChangesAsync();
        }

        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
        var cat = await catalog.CreateCategoryAsync($"PurCat-{suffix}");
        Assert.Equal(CatalogOutcome.Succeeded, cat.Outcome);
        var baseUnitId = await ClothingStoreERP.IntegrationTests.Catalog.CatalogTestBaseUnit.EnsureActiveUnitIdAsync(catalog);
        var prod = await catalog.CreateProductAsync(new CreateProductInput(
            $"PurProd-{suffix}",
            cat.Value,
            null,
            null,
            [new CreateVariantInput($"PUR-SKU-{suffix}", 250m, null, "L", "Black", BaseUnitId: baseUnitId)]));
        Assert.Equal(CatalogOutcome.Succeeded, prod.Outcome);
        var detail = (await catalog.GetProductAsync(prod.Value)).Value!;

        return new TestFixture(suffix, adminUser.Id, warehouse.Id, detail.Id, detail.Variants.Single().Id);
    }
}
