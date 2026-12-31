using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Accounting;

public sealed class AccountingIntegrationSetupSqlTests
{
    [Acc001SqlServerFact]
    public async Task ReadinessActivationDeactivationAuditCutoverLockAndSalesReturnGuardWorkEndToEnd()
    {
        var connStr = Acc001SqlServerFactAttribute.RequireApprovedConnectionString();
        var now = new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);
        var cutover = new DateOnly(2026, 6, 1);

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        serviceCollection.AddSingleton<TimeProvider>(new AccountingMutableTimeProvider(now));
        serviceCollection.AddInfrastructure(connStr);

        await using var sp = serviceCollection.BuildServiceProvider();

        string adminId;
        string inactiveAdminId;
        Guid variantId;
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            await db.Database.MigrateAsync();

            var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleMgr = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            if (!await roleMgr.RoleExistsAsync("Admin"))
            {
                await roleMgr.CreateAsync(new IdentityRole("Admin"));
            }

            adminId = (await EnsureUserAsync(userMgr, $"seed-admin-{Guid.NewGuid():N}", active: true, "Admin")).Id;
            inactiveAdminId = (await EnsureUserAsync(userMgr, $"seed-inactive-{Guid.NewGuid():N}", active: false, "Admin")).Id;

            var seed = scope.ServiceProvider.GetRequiredService<IAccountingSeedProvisioner>();
            await seed.ProvisionAsync(adminId);

            var warehouse = scope.ServiceProvider.GetRequiredService<IDefaultWarehouseSetupWorkflow>();
            await warehouse.ProvisionAsync();

            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();
            var cutoverRes = await accounting.SetCutoverDateAsync(new SetCutoverDateInput(cutover), adminId);
            Assert.True(cutoverRes.Succeeded);

            var workflow = scope.ServiceProvider.GetRequiredService<IAccountingIntegrationSetupWorkflow>();
            var readiness = await workflow.GetReadinessAsync();
            Assert.True(readiness.Succeeded);
            Assert.NotNull(readiness.Value);

            // Inactive admin is rejected.
            var inactiveRes = await workflow.UpdateFlagsAsync(
                new UpdateAccountingIntegrationFlagsInput(true, true, true, readiness.Value!.RowVersionBase64, true, "Test"),
                inactiveAdminId);
            Assert.Equal(AccountingIntegrationSetupOutcome.Forbidden, inactiveRes.Outcome);

            // Mixed state rejected.
            var mixedRes = await workflow.UpdateFlagsAsync(
                new UpdateAccountingIntegrationFlagsInput(true, false, false, readiness.Value.RowVersionBase64, true, "Test"),
                adminId);
            Assert.Equal(AccountingIntegrationSetupOutcome.ValidationFailed, mixedRes.Outcome);

            // Stale RowVersion rejected.
            var staleRes = await workflow.UpdateFlagsAsync(
                new UpdateAccountingIntegrationFlagsInput(true, true, true, Convert.ToBase64String([1, 2, 3, 4, 5, 6, 7, 8]), true, "Test"),
                adminId);
            Assert.Equal(AccountingIntegrationSetupOutcome.Conflict, staleRes.Outcome);

            if (readiness.Value.AllInactive && readiness.Value.CanActivateAll)
            {
                // Clean DB activation succeeds and writes exactly 1 audit log.
                var beforeAudits = await db.AccountingIntegrationAuditLogs.AsNoTracking().CountAsync();
                var actRes = await workflow.UpdateFlagsAsync(
                    new UpdateAccountingIntegrationFlagsInput(true, true, true, readiness.Value.RowVersionBase64, true, "Clean go-live"),
                    adminId);
                Assert.True(actRes.Succeeded);

                var afterAudits = await db.AccountingIntegrationAuditLogs.AsNoTracking().CountAsync();
                Assert.Equal(beforeAudits + 1, afterAudits);

                // CutoverDate is now locked while flags are active.
                var lockedCutover = await accounting.SetCutoverDateAsync(new SetCutoverDateInput(cutover.AddDays(1)), adminId);
                Assert.False(lockedCutover.Succeeded);
                Assert.Equal("CutoverDateLocked", lockedCutover.Errors!.First().Code);

                // Deactivation succeeds when no JEs or post-cutover activity exist.
                var afterReadiness = await workflow.GetReadinessAsync();
                var deactRes = await workflow.UpdateFlagsAsync(
                    new UpdateAccountingIntegrationFlagsInput(false, false, false, afterReadiness.Value!.RowVersionBase64, true, "Revert test"),
                    adminId);
                Assert.True(deactRes.Succeeded);
            }

            // Create a product variant & pre-integration sales invoice while Sales flag is OFF, then verify Sales Return guard fails closed when ON.
            var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
            var inv = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();

            var tag = Guid.NewGuid().ToString("N")[..8];
            var catId = (await catalog.CreateCategoryAsync($"Cat-{tag}")).Value;
            var baseUnitId = await ClothingStoreERP.IntegrationTests.Catalog.CatalogTestBaseUnit.EnsureActiveUnitIdAsync(catalog);
            var prodId = (await catalog.CreateProductAsync(new CreateProductInput(
                $"Prod-{tag}",
                catId,
                null,
                null,
                [new CreateVariantInput($"SKU-{tag}", 200m, null, "L", "Black", BaseUnitId: baseUnitId)]))).Value;
            var product = (await catalog.GetProductAsync(prodId)).Value!;
            variantId = product.Variants.Single().Id;

            await inv.PostOpeningBalanceBatchAsync(
                new CreateOpeningBalanceBatchInput(
                    [new OpeningBalanceLineInput(variantId, 5m, TotalValue: 500m)],
                    $"Pre-int stock {tag}"),
                adminId);

            var saleRes = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null,
                    SaleType.Cash,
                    cutover,
                    DiscountType.None,
                    0m,
                    [new SalesInvoiceLineInput(variantId, 2m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 400m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, saleRes.Outcome);

            // Activation must now be blocked because operational docs exist.
            var blockedReadiness = await workflow.GetReadinessAsync();
            Assert.False(blockedReadiness.Value!.CanActivateAll);
            Assert.Contains("SalesDocumentsExist", blockedReadiness.Value.GlobalActivationBlockingCodes);
            Assert.Contains("InventoryDocumentsExist", blockedReadiness.Value.GlobalActivationBlockingCodes);

            // Force Sales flag ON only to verify Sales Return fails closed without original JE.
            await db.Database.ExecuteSqlRawAsync("UPDATE AccountingSettings SET IsSalesIntegrationActive = 1 WHERE Id = 1;");
            try
            {
                var invoice = await db.SalesInvoices.Include(i => i.Lines).SingleAsync(i => i.Id == saleRes.Value);
                var returnRes = await sales.CreateAndApproveReturnAsync(
                    new CreateSalesReturnInput(
                        invoice.Id,
                        cutover,
                        SalesReturnType.RefundOnly,
                        $"Pre-int return {tag}",
                        [new SalesReturnLineInput(invoice.Lines.First().Id, 1m)],
                        CashRefundAmount: 200m,
                        CustomerCreditAmount: 0m,
                        BalanceReductionAmount: 0m),
                    adminId);

                Assert.NotEqual(SalesOutcome.Succeeded, returnRes.Outcome);
                Assert.Contains(returnRes.Errors!, e => e.Code == "OriginalJournalEntryNotFound");
                Assert.Equal(0, await db.SalesReturns.AsNoTracking().CountAsync(r => r.SalesInvoiceId == invoice.Id));
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("UPDATE AccountingSettings SET IsPurchasingIntegrationActive = 0, IsSalesIntegrationActive = 0, IsInventoryIntegrationActive = 0 WHERE Id = 1;");
            }
        }
    }

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> userMgr,
        string userName,
        bool active,
        string role)
    {
        var user = new ApplicationUser { UserName = userName, Email = $"{userName}@test.local", IsActive = active };
        var create = await userMgr.CreateAsync(user, "StrongTest!123");
        Assert.True(create.Succeeded);
        await userMgr.AddToRoleAsync(user, role);
        return user;
    }
}
