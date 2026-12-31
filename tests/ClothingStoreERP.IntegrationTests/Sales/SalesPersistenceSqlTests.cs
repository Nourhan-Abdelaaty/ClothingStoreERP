using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Sales;

[Collection(Sales001SqlTestCollection.Name)]
public sealed class SalesPersistenceSqlTests
{
    private static readonly DateOnly Today = new(2026, 12, 21);
    private readonly Sales001WebApplicationFactory _factory;

    public SalesPersistenceSqlTests(Sales001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Sales001SqlServerFact]
    public async Task ExchangeOfAnExchange_IncludesExchangeOffsetWhenCalculatingRemainingBalance()
    {
        var fixture = await PrepareFixtureAsync(initialStockA: 5m, initialStockB: 5m);
        using var scope = _factory.Services.CreateScope();
        var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();

        var customerId = (await sales.CreateCustomerAsync(
            new CreateCustomerInput($"ExchCust-{fixture.Suffix}", CreditLimit: 500m),
            fixture.AdminUserId)).Value;

        // 1. Original invoice: 1 x A (200 EGP), paid in full.
        var origId = (await sales.CompletePosSaleAsync(
            new CompletePosSaleInput(
                customerId,
                SaleType.Cash,
                Today,
                DiscountType.None,
                0m,
                [new SalesInvoiceLineInput(fixture.VariantAId, 1m)],
                [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
            fixture.AdminUserId)).Value;

        var origInv = (await sales.GetInvoiceAsync(origId)).Value!;
        var origLineId = origInv.Lines.Single().Id;

        // 2. Exchange 1: return 1 x A (200 EGP) for 1 x B (200 EGP). Exchange offset = 200, activePaid = 0.
        var ret1 = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                origId,
                Today,
                SalesReturnType.Exchange,
                "First exchange",
                [new SalesReturnLineInput(origLineId, 1m)],
                CashRefundAmount: 0m,
                CustomerCreditAmount: 0m,
                BalanceReductionAmount: 0m,
                ReplacementLines: [new SalesInvoiceLineInput(fixture.VariantBId, 1m)]),
            fixture.AdminUserId);
        Assert.Equal(SalesOutcome.Succeeded, ret1.Outcome);

        var ret1Detail = (await sales.GetReturnAsync(ret1.Value)).Value!;
        Assert.NotNull(ret1Detail.ExchangeSalesInvoiceId);
        var replacementInvId = ret1Detail.ExchangeSalesInvoiceId!.Value;
        var replacementInv = (await sales.GetInvoiceAsync(replacementInvId)).Value!;
        Assert.Equal(0m, replacementInv.RemainingBalance);
        var replacementLineId = replacementInv.Lines.Single().Id;

        // 3. Exchange-of-an-exchange: attempting BalanceReductionAmount > 0 on settled replacement invoice must fail.
        var invalidSecondReturn = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                replacementInvId,
                Today,
                SalesReturnType.RefundOnly,
                "Return from replacement invoice",
                [new SalesReturnLineInput(replacementLineId, 1m)],
                CashRefundAmount: 0m,
                CustomerCreditAmount: 0m,
                BalanceReductionAmount: 200m),
            fixture.AdminUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, invalidSecondReturn.Outcome);
        Assert.Contains(invalidSecondReturn.Errors!, e => e.Code == "BalanceReductionExceedsRemaining");

        // Valid settlement as CustomerCredit succeeds and keeps statement balance consistent.
        var validSecondReturn = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                replacementInvId,
                Today,
                SalesReturnType.RefundOnly,
                "Return from replacement invoice to credit",
                [new SalesReturnLineInput(replacementLineId, 1m)],
                CashRefundAmount: 0m,
                CustomerCreditAmount: 200m,
                BalanceReductionAmount: 0m),
            fixture.AdminUserId);
        Assert.Equal(SalesOutcome.Succeeded, validSecondReturn.Outcome);

        var statement = (await sales.GetCustomerStatementAsync(new CustomerStatementCriteria(customerId))).Value!;
        Assert.Equal(0m, statement.CurrentOutstanding);
        Assert.Equal(200m, statement.CustomerCreditBalance);
    }

    [Sales001SqlServerFact]
    public async Task PartialReturns_RestoreStockOnceAndRespectRemainingReturnableQty()
    {
        var fixture = await PrepareFixtureAsync(initialStockA: 5m, initialStockB: 0m);
        using var scope = _factory.Services.CreateScope();
        var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var invId = (await sales.CompletePosSaleAsync(
            new CompletePosSaleInput(
                null,
                SaleType.Cash,
                Today,
                DiscountType.FixedAmount,
                20m,
                [new SalesInvoiceLineInput(fixture.VariantAId, 3m)],
                [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 580m)]),
            fixture.AdminUserId)).Value;

        var inv = (await sales.GetInvoiceAsync(invId)).Value!;
        var lineId = inv.Lines.Single().Id;

        // First partial return: 1 of 3 units (round2(580 * 1/3) = 193.33).
        var r1 = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                invId,
                Today,
                SalesReturnType.RefundOnly,
                "Partial 1",
                [new SalesReturnLineInput(lineId, 1m)],
                CashRefundAmount: 193.33m),
            fixture.AdminUserId);
        Assert.Equal(SalesOutcome.Succeeded, r1.Outcome);

        // Over-return rejected (remaining = 2, requested = 3).
        var over = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                invId,
                Today,
                SalesReturnType.RefundOnly,
                "Too many",
                [new SalesReturnLineInput(lineId, 3m)],
                CashRefundAmount: 386.67m),
            fixture.AdminUserId);
        Assert.NotEqual(SalesOutcome.Succeeded, over.Outcome);

        // Final return absorbs rounding remainder (580 - 193.33 = 386.67).
        var r2 = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                invId,
                Today,
                SalesReturnType.RefundOnly,
                "Partial 2",
                [new SalesReturnLineInput(lineId, 2m)],
                CashRefundAmount: 386.67m),
            fixture.AdminUserId);
        Assert.Equal(SalesOutcome.Succeeded, r2.Outcome);

        var bal = await db.StockBalances.AsNoTracking()
            .SingleAsync(b => b.WarehouseId == fixture.WarehouseId && b.ProductVariantId == fixture.VariantAId);
        Assert.Equal(5m, bal.QuantityOnHand);

        var returnMovements = await db.StockMovements.AsNoTracking()
            .Where(m => m.MovementType == StockMovementType.SalesReturn && m.ProductVariantId == fixture.VariantAId)
            .ToListAsync();
        Assert.Equal(2, returnMovements.Count);
    }

    [Sales001SqlServerFact]
    public async Task WalkInCheaperExchange_RefundsCashOnlyAndCreatesZeroCustomerCreditEntries()
    {
        var fixture = await PrepareFixtureAsync(initialStockA: 5m, initialStockB: 5m);
        using var scope = _factory.Services.CreateScope();
        var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // Walk-in buys 1 x B (200 EGP).
        var invId = (await sales.CompletePosSaleAsync(
            new CompletePosSaleInput(
                null,
                SaleType.Cash,
                Today,
                DiscountType.None,
                0m,
                [new SalesInvoiceLineInput(fixture.VariantBId, 1m)],
                [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
            fixture.AdminUserId)).Value;
        var lineId = (await sales.GetInvoiceAsync(invId)).Value!.Lines.Single().Id;

        // Attempting to retain excess as CustomerCredit must fail (EC-01).
        var bad = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                invId,
                Today,
                SalesReturnType.Exchange,
                "Walk-in credit rejected",
                [new SalesReturnLineInput(lineId, 1m)],
                CashRefundAmount: 0m,
                CustomerCreditAmount: 50m,
                ReplacementLines: [new SalesInvoiceLineInput(fixture.VariantCheapId, 1m)]),
            fixture.AdminUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, bad.Outcome);

        // Cash refund of 50 EGP succeeds with zero CustomerCreditEntry rows.
        var ok = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                invId,
                Today,
                SalesReturnType.Exchange,
                "Walk-in cash excess",
                [new SalesReturnLineInput(lineId, 1m)],
                CashRefundAmount: 50m,
                CustomerCreditAmount: 0m,
                ReplacementLines: [new SalesInvoiceLineInput(fixture.VariantCheapId, 1m)]),
            fixture.AdminUserId);
        Assert.Equal(SalesOutcome.Succeeded, ok.Outcome);

        var retDetail = (await sales.GetReturnAsync(ok.Value)).Value!;
        Assert.NotNull(retDetail.ExchangeSalesInvoiceId);
        var repInv = (await sales.GetInvoiceAsync(retDetail.ExchangeSalesInvoiceId!.Value)).Value!;
        Assert.Equal(ok.Value, repInv.ExchangeForReturnId);

        var creditEntriesCount = await db.CustomerCreditEntries.AsNoTracking()
            .CountAsync(e => e.SalesReturnId == ok.Value);
        Assert.Equal(0, creditEntriesCount);
    }

    [Sales001SqlServerFact]
    public async Task MoreExpensiveWalkInExchange_RequiresFullDifferencePaymentAndRollsBackOnPartial()
    {
        var fixture = await PrepareFixtureAsync(initialStockA: 5m, initialStockB: 5m);
        using var scope = _factory.Services.CreateScope();
        var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // Walk-in buys 1 x Cheap (150 EGP).
        var invId = (await sales.CompletePosSaleAsync(
            new CompletePosSaleInput(
                null,
                SaleType.Cash,
                Today,
                DiscountType.None,
                0m,
                [new SalesInvoiceLineInput(fixture.VariantCheapId, 1m)],
                [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 150m)]),
            fixture.AdminUserId)).Value;
        var lineId = (await sales.GetInvoiceAsync(invId)).Value!.Lines.Single().Id;

        // Exchange for 1 x A (200 EGP) paying only 20 EGP difference must roll back completely (UD-01).
        var partial = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                invId,
                Today,
                SalesReturnType.Exchange,
                "Partial diff",
                [new SalesReturnLineInput(lineId, 1m)],
                ReplacementLines: [new SalesInvoiceLineInput(fixture.VariantAId, 1m)],
                ReplacementPayments: [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 20m)]),
            fixture.AdminUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, partial.Outcome);

        var returnsCount = await db.SalesReturns.AsNoTracking().CountAsync(r => r.SalesInvoiceId == invId);
        Assert.Equal(0, returnsCount);

        // Full 50 EGP difference succeeds.
        var full = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                invId,
                Today,
                SalesReturnType.Exchange,
                "Full diff",
                [new SalesReturnLineInput(lineId, 1m)],
                ReplacementLines: [new SalesInvoiceLineInput(fixture.VariantAId, 1m)],
                ReplacementPayments: [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 50m)]),
            fixture.AdminUserId);
        Assert.Equal(SalesOutcome.Succeeded, full.Outcome);
    }

    [Sales001SqlServerFact]
    public async Task RefundCap_RejectsRefundExceedingActualPaidAmount()
    {
        var fixture = await PrepareFixtureAsync(initialStockA: 5m, initialStockB: 0m);
        using var scope = _factory.Services.CreateScope();
        var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();

        var customerId = (await sales.CreateCustomerAsync(
            new CreateCustomerInput($"CapCust-{fixture.Suffix}", CreditLimit: 500m),
            fixture.AdminUserId)).Value;

        // Credit sale 200 EGP, only 80 EGP paid.
        var invId = (await sales.CompletePosSaleAsync(
            new CompletePosSaleInput(
                customerId,
                SaleType.Credit,
                Today,
                DiscountType.None,
                0m,
                [new SalesInvoiceLineInput(fixture.VariantAId, 1m)],
                [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 80m)]),
            fixture.AdminUserId)).Value;
        var lineId = (await sales.GetInvoiceAsync(invId)).Value!.Lines.Single().Id;

        var exceedCap = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                invId,
                Today,
                SalesReturnType.RefundOnly,
                "Exceed paid cap",
                [new SalesReturnLineInput(lineId, 1m)],
                CashRefundAmount: 100m,
                BalanceReductionAmount: 100m),
            fixture.AdminUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, exceedCap.Outcome);
        Assert.Contains(exceedCap.Errors!, e => e.Code == "CashRefundExceedsPaidAmount");
    }

    [Sales001SqlServerFact]
    public async Task CustomerCredit_UsageAndVoidPaymentReversalKeepLedgerConsistent()
    {
        var fixture = await PrepareFixtureAsync(initialStockA: 5m, initialStockB: 0m);
        using var scope = _factory.Services.CreateScope();
        var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();

        var customerId = (await sales.CreateCustomerAsync(
            new CreateCustomerInput($"CredCust-{fixture.Suffix}", CreditLimit: 500m),
            fixture.AdminUserId)).Value;

        var inv1 = (await sales.CompletePosSaleAsync(
            new CompletePosSaleInput(
                customerId,
                SaleType.Cash,
                Today,
                DiscountType.None,
                0m,
                [new SalesInvoiceLineInput(fixture.VariantAId, 1m)],
                [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
            fixture.AdminUserId)).Value;
        var line1 = (await sales.GetInvoiceAsync(inv1)).Value!.Lines.Single().Id;

        // Return to CustomerCredit (balance = 200).
        var ret = await sales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                inv1,
                Today,
                SalesReturnType.RefundOnly,
                "Issue credit",
                [new SalesReturnLineInput(line1, 1m)],
                CustomerCreditAmount: 200m),
            fixture.AdminUserId);
        Assert.Equal(SalesOutcome.Succeeded, ret.Outcome);

        // Use 150 CustomerCredit on inv2 (balance = 50).
        var inv2 = (await sales.CompletePosSaleAsync(
            new CompletePosSaleInput(
                customerId,
                SaleType.Cash,
                Today,
                DiscountType.None,
                0m,
                [new SalesInvoiceLineInput(fixture.VariantAId, 1m)],
                [
                    new PaymentMethodAllocationInput(SalesPaymentMethod.CustomerCredit, 150m),
                    new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 50m)
                ]),
            fixture.AdminUserId)).Value;

        var payId = (await sales.GetInvoiceAsync(inv2)).Value!.Payments.Single().Id;
        var custAfterUse = (await sales.GetCustomerAsync(customerId)).Value!;
        Assert.Equal(50m, custAfterUse.CustomerCreditBalance);

        // Void payment restores 150 credit (balance = 200) and increases outstanding by 200.
        var voidResult = await sales.VoidPaymentAsync(new VoidSalesPaymentInput(payId, "Entered in error"), fixture.AdminUserId);
        Assert.Equal(SalesOutcome.Succeeded, voidResult.Outcome);

        var statement = (await sales.GetCustomerStatementAsync(new CustomerStatementCriteria(customerId))).Value!;
        Assert.Equal(200m, statement.CustomerCreditBalance);
        Assert.Equal(200m, statement.CurrentOutstanding);
        Assert.Contains(statement.Rows, r => r.IsVoided);
    }

    [Sales001SqlServerFact]
    public async Task ConcurrentPosSales_ForLastUnit_PreventsNegativeStock()
    {
        var fixture = await PrepareFixtureAsync(initialStockA: 1m, initialStockB: 0m);

        using var scope1 = _factory.Services.CreateScope();
        using var scope2 = _factory.Services.CreateScope();
        var sales1 = scope1.ServiceProvider.GetRequiredService<ISalesUseCases>();
        var sales2 = scope2.ServiceProvider.GetRequiredService<ISalesUseCases>();

        var input = new CompletePosSaleInput(
            null,
            SaleType.Cash,
            Today,
            DiscountType.None,
            0m,
            [new SalesInvoiceLineInput(fixture.VariantAId, 1m)],
            [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]);

        var results = await Task.WhenAll(
            sales1.CompletePosSaleAsync(input, fixture.AdminUserId),
            sales2.CompletePosSaleAsync(input, fixture.AdminUserId));

        Assert.Single(results, r => r.Outcome == SalesOutcome.Succeeded);
        Assert.Single(results, r => r.Outcome == SalesOutcome.InsufficientStock);

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var bal = await db.StockBalances.AsNoTracking()
            .SingleAsync(b => b.WarehouseId == fixture.WarehouseId && b.ProductVariantId == fixture.VariantAId);
        Assert.Equal(0m, bal.QuantityOnHand);
    }

    [Sales001SqlServerFact]
    public async Task ConcurrentReturns_OnSameLine_RestoreStockExactlyOnce()
    {
        var fixture = await PrepareFixtureAsync(initialStockA: 2m, initialStockB: 0m);
        using var setupScope = _factory.Services.CreateScope();
        var setupSales = setupScope.ServiceProvider.GetRequiredService<ISalesUseCases>();

        var invId = (await setupSales.CompletePosSaleAsync(
            new CompletePosSaleInput(
                null,
                SaleType.Cash,
                Today,
                DiscountType.None,
                0m,
                [new SalesInvoiceLineInput(fixture.VariantAId, 1m)],
                [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
            fixture.AdminUserId)).Value;
        var lineId = (await setupSales.GetInvoiceAsync(invId)).Value!.Lines.Single().Id;

        using var scope1 = _factory.Services.CreateScope();
        using var scope2 = _factory.Services.CreateScope();
        var sales1 = scope1.ServiceProvider.GetRequiredService<ISalesUseCases>();
        var sales2 = scope2.ServiceProvider.GetRequiredService<ISalesUseCases>();

        var req = new CreateSalesReturnInput(
            invId,
            Today,
            SalesReturnType.RefundOnly,
            "Concurrent return",
            [new SalesReturnLineInput(lineId, 1m)],
            CashRefundAmount: 200m);

        var results = await Task.WhenAll(
            sales1.CreateAndApproveReturnAsync(req, fixture.AdminUserId),
            sales2.CreateAndApproveReturnAsync(req, fixture.AdminUserId));

        Assert.Single(results, r => r.Outcome == SalesOutcome.Succeeded);
        Assert.Single(results, r => r.Outcome != SalesOutcome.Succeeded);

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var bal = await db.StockBalances.AsNoTracking()
            .SingleAsync(b => b.WarehouseId == fixture.WarehouseId && b.ProductVariantId == fixture.VariantAId);
        Assert.Equal(2m, bal.QuantityOnHand);
    }

    [Sales001SqlServerFact]
    public async Task ConcurrentCustomerCreditUsage_CannotOverspendBalance()
    {
        var fixture = await PrepareFixtureAsync(initialStockA: 5m, initialStockB: 0m);
        using var setupScope = _factory.Services.CreateScope();
        var setupSales = setupScope.ServiceProvider.GetRequiredService<ISalesUseCases>();

        var customerId = (await setupSales.CreateCustomerAsync(
            new CreateCustomerInput($"ConcCred-{fixture.Suffix}", CreditLimit: 0m),
            fixture.AdminUserId)).Value;

        var seedInv = (await setupSales.CompletePosSaleAsync(
            new CompletePosSaleInput(
                customerId,
                SaleType.Cash,
                Today,
                DiscountType.None,
                0m,
                [new SalesInvoiceLineInput(fixture.VariantAId, 1m)],
                [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
            fixture.AdminUserId)).Value;
        var seedLine = (await setupSales.GetInvoiceAsync(seedInv)).Value!.Lines.Single().Id;

        Assert.Equal(SalesOutcome.Succeeded, (await setupSales.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(seedInv, Today, SalesReturnType.RefundOnly, "Seed credit", [new SalesReturnLineInput(seedLine, 1m)], CustomerCreditAmount: 200m),
            fixture.AdminUserId)).Outcome);

        using var scope1 = _factory.Services.CreateScope();
        using var scope2 = _factory.Services.CreateScope();
        var sales1 = scope1.ServiceProvider.GetRequiredService<ISalesUseCases>();
        var sales2 = scope2.ServiceProvider.GetRequiredService<ISalesUseCases>();

        var input = new CompletePosSaleInput(
            customerId,
            SaleType.Cash,
            Today,
            DiscountType.None,
            0m,
            [new SalesInvoiceLineInput(fixture.VariantAId, 1m)],
            [new PaymentMethodAllocationInput(SalesPaymentMethod.CustomerCredit, 200m)]);

        var results = await Task.WhenAll(
            sales1.CompletePosSaleAsync(input, fixture.AdminUserId),
            sales2.CompletePosSaleAsync(input, fixture.AdminUserId));

        Assert.Single(results, r => r.Outcome == SalesOutcome.Succeeded);
        Assert.Single(results, r => r.Outcome == SalesOutcome.InsufficientCustomerCredit);

        using var verifyScope = _factory.Services.CreateScope();
        var verifySales = verifyScope.ServiceProvider.GetRequiredService<ISalesUseCases>();
        var cust = (await verifySales.GetCustomerAsync(customerId)).Value!;
        Assert.Equal(0m, cust.CustomerCreditBalance);
    }

    [Sales001SqlServerFact]
    public async Task AppLockTimeout_ReturnsConflictWithoutPartialWrites()
    {
        var fixture = await PrepareFixtureAsync(initialStockA: 5m, initialStockB: 0m);
        var connStr = Sales001SqlServerFactAttribute.RequireApprovedConnectionString();

        int preInvoiceCount;
        int preMovementCount;
        using (var preScope = _factory.Services.CreateScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            preInvoiceCount = await preDb.SalesInvoices.AsNoTracking()
                .CountAsync(i => i.CreatedByUserId == fixture.AdminUserId);
            preMovementCount = await preDb.StockMovements.AsNoTracking()
                .CountAsync(m => m.ProductVariantId == fixture.VariantAId);
        }

        await using var lockConn = new SqlConnection(connStr);
        await lockConn.OpenAsync();
        await using var lockTx = lockConn.BeginTransaction();
        await using var cmd = lockConn.CreateCommand();
        cmd.Transaction = lockTx;
        cmd.CommandText = "EXEC sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;";
        cmd.Parameters.AddWithValue("@res", $"ClothingStoreERP:Inventory:Balance:{fixture.WarehouseId:N}:{fixture.VariantAId:N}");
        await cmd.ExecuteNonQueryAsync();

        try
        {
            using var scope = _factory.Services.CreateScope();
            var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
            var result = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null,
                    SaleType.Cash,
                    Today,
                    DiscountType.None,
                    0m,
                    [new SalesInvoiceLineInput(fixture.VariantAId, 1m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
                fixture.AdminUserId);

            Assert.Equal(SalesOutcome.Conflict, result.Outcome);
        }
        finally
        {
            await lockTx.RollbackAsync();
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var balance = await verifyDb.StockBalances.AsNoTracking()
            .SingleAsync(b => b.WarehouseId == fixture.WarehouseId && b.ProductVariantId == fixture.VariantAId);
        Assert.Equal(5m, balance.QuantityOnHand);

        var postInvoiceCount = await verifyDb.SalesInvoices.AsNoTracking()
            .CountAsync(i => i.CreatedByUserId == fixture.AdminUserId);
        Assert.Equal(preInvoiceCount, postInvoiceCount);

        var postMovementCount = await verifyDb.StockMovements.AsNoTracking()
            .CountAsync(m => m.ProductVariantId == fixture.VariantAId);
        Assert.Equal(preMovementCount, postMovementCount);
    }

    private sealed record SalesTestFixture(
        string Suffix,
        string AdminUserId,
        Guid WarehouseId,
        Guid VariantAId,
        Guid VariantBId,
        Guid VariantCheapId);

    private async Task<SalesTestFixture> PrepareFixtureAsync(decimal initialStockA, decimal initialStockB)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Sales001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = new ApplicationUser
        {
            UserName = $"sales-admin-{suffix}",
            Email = $"sales-admin-{suffix}@example.com",
            EmailConfirmed = true
        };
        Assert.True((await userManager.CreateAsync(admin, "Test@123456!")).Succeeded);

        var warehouse = await db.Warehouses.SingleAsync(w => w.IsDefault && w.IsActive);

        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
        var cat = await catalog.CreateCategoryAsync($"Cat-{suffix}");
        Assert.Equal(CatalogOutcome.Succeeded, cat.Outcome);
        var baseUnitId = await ClothingStoreERP.IntegrationTests.Catalog.CatalogTestBaseUnit.EnsureActiveUnitIdAsync(catalog);
        var prod = await catalog.CreateProductAsync(new CreateProductInput(
            $"Prod-{suffix}",
            cat.Value,
            null,
            null,
            [
                new CreateVariantInput($"SKU-A-{suffix}", 200m, $"BC-A-{suffix}", "L", "Black", BaseUnitId: baseUnitId),
                new CreateVariantInput($"SKU-B-{suffix}", 200m, $"BC-B-{suffix}", "M", "Blue", BaseUnitId: baseUnitId),
                new CreateVariantInput($"SKU-C-{suffix}", 150m, $"BC-C-{suffix}", "S", "White", BaseUnitId: baseUnitId)
            ]));
        Assert.Equal(CatalogOutcome.Succeeded, prod.Outcome);
        var detail = (await catalog.GetProductAsync(prod.Value)).Value!;

        var varA = detail.Variants.Single(v => v.Sku == $"SKU-A-{suffix}").Id;
        var varB = detail.Variants.Single(v => v.Sku == $"SKU-B-{suffix}").Id;
        var varCheap = detail.Variants.Single(v => v.Sku == $"SKU-C-{suffix}").Id;

        var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
        if (initialStockA > 0m)
        {
            await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(varA, StockMovementDirection.Increase, initialStockA, "Sales test seed"),
                admin.Id);
        }
        if (initialStockB > 0m)
        {
            await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(varB, StockMovementDirection.Increase, initialStockB, "Sales test seed"),
                admin.Id);
        }
        await inventory.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(varCheap, StockMovementDirection.Increase, 5m, "Sales test seed"),
            admin.Id);

        return new SalesTestFixture(suffix, admin.Id, warehouse.Id, varA, varB, varCheap);
    }
}
