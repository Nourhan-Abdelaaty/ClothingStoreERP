using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Inventory;

[Collection(Inv001SqlTestCollection.Name)]
public sealed class InventoryPersistenceSqlTests
{
    private readonly Inv001WebApplicationFactory _factory;

    public InventoryPersistenceSqlTests(Inv001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Inv001SqlServerFact]
    public async Task SqlServerEnforcesFilteredUniqueIndexesAndCheckConstraints()
    {
        await using var provider = await CreateValidatedProviderAsync(new MutableTimeProvider(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero)));
        var fixture = await SeedCatalogAndUserAsync(provider, includeDefaultWarehouse: true);

        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // 1. IX_Warehouses_IsDefault: at most one default warehouse.
        var duplicateDefault = Warehouse.Create($"ALT-{fixture.Suffix[..8]}", "Alternate Default", isDefault: true, isActive: true);
        db.Warehouses.Add(duplicateDefault);
        var defaultEx = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains(FindSqlException(defaultEx)?.Number ?? 0, new[] { 2601, 2627 });
        db.ChangeTracker.Clear();

        // 2. CK_StockBalances_QuantityOnHand_NonNegative (547).
        var balanceId = Guid.NewGuid();
        var checkBalanceEx = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [StockBalances] ([Id], [WarehouseId], [ProductId], [ProductVariantId], [QuantityOnHand], [UpdatedAtUtc])
                VALUES ({balanceId}, {fixture.WarehouseId}, {fixture.ProductId}, {fixture.VariantAId}, CAST(-0.001 AS decimal(18,3)), {DateTimeOffset.UtcNow});
                """));
        Assert.Equal(547, checkBalanceEx.Number);

        // 3. CK_StockMovements_Quantity_Positive (547).
        var zeroMovementId = Guid.NewGuid();
        var checkMovementQtyEx = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [StockMovements]
                    ([Id], [WarehouseId], [ProductId], [ProductVariantId], [SkuSnapshot], [MovementType], [Direction], [Quantity], [BalanceAfter], [SourceType], [Reason], [OccurredAtUtc], [PerformedByUserId])
                VALUES
                    ({zeroMovementId}, {fixture.WarehouseId}, {fixture.ProductId}, {fixture.VariantAId}, {fixture.SkuA}, {(int)StockMovementType.ManualAdjustment}, {(int)StockMovementDirection.Increase}, CAST(0 AS decimal(18,3)), CAST(0 AS decimal(18,3)), {(int)StockMovementSource.ManualAdjustment}, N'Check test', {DateTimeOffset.UtcNow}, {fixture.UserId});
                """));
        Assert.Equal(547, checkMovementQtyEx.Number);

        // 4. CK_StockMovements_BalanceAfter_NonNegative (547).
        var negBalAfterId = Guid.NewGuid();
        var checkBalAfterEx = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [StockMovements]
                    ([Id], [WarehouseId], [ProductId], [ProductVariantId], [SkuSnapshot], [MovementType], [Direction], [Quantity], [BalanceAfter], [SourceType], [Reason], [OccurredAtUtc], [PerformedByUserId])
                VALUES
                    ({negBalAfterId}, {fixture.WarehouseId}, {fixture.ProductId}, {fixture.VariantAId}, {fixture.SkuA}, {(int)StockMovementType.ManualAdjustment}, {(int)StockMovementDirection.Increase}, CAST(1.000 AS decimal(18,3)), CAST(-0.500 AS decimal(18,3)), {(int)StockMovementSource.ManualAdjustment}, N'Check test', {DateTimeOffset.UtcNow}, {fixture.UserId});
                """));
        Assert.Equal(547, checkBalAfterEx.Number);

        // 5. UX_StockMovements_OpeningBalance_Warehouse_Variant (filtered WHERE MovementType = 1).
        var ob1 = Guid.NewGuid();
        var ob2 = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [StockMovements]
                ([Id], [WarehouseId], [ProductId], [ProductVariantId], [SkuSnapshot], [MovementType], [Direction], [Quantity], [BalanceAfter], [SourceType], [Reason], [OccurredAtUtc], [PerformedByUserId])
            VALUES
                ({ob1}, {fixture.WarehouseId}, {fixture.ProductId}, {fixture.VariantAId}, {fixture.SkuA}, {(int)StockMovementType.OpeningBalance}, {(int)StockMovementDirection.Increase}, CAST(1.250 AS decimal(18,3)), CAST(1.250 AS decimal(18,3)), {(int)StockMovementSource.OpeningBalance}, N'Opening balance', {DateTimeOffset.UtcNow}, {fixture.UserId});
            """);

        var dupObEx = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [StockMovements]
                    ([Id], [WarehouseId], [ProductId], [ProductVariantId], [SkuSnapshot], [MovementType], [Direction], [Quantity], [BalanceAfter], [SourceType], [Reason], [OccurredAtUtc], [PerformedByUserId])
                VALUES
                    ({ob2}, {fixture.WarehouseId}, {fixture.ProductId}, {fixture.VariantAId}, {fixture.SkuA}, {(int)StockMovementType.OpeningBalance}, {(int)StockMovementDirection.Increase}, CAST(2.000 AS decimal(18,3)), CAST(3.250 AS decimal(18,3)), {(int)StockMovementSource.OpeningBalance}, N'Opening balance', {DateTimeOffset.UtcNow}, {fixture.UserId});
                """));
        Assert.Contains(dupObEx.Number, new[] { 2601, 2627 });

        // 6. StockMovement immutability guard in ApplicationDbContext.
        var trackedMovement = await db.StockMovements.SingleAsync(m => m.Id == ob1);
        db.Entry(trackedMovement).State = EntityState.Modified;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.Entry(trackedMovement).State = EntityState.Deleted;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        // 7. Verify decimal(18,3) fractional precision persisted accurately.
        Assert.Equal(1.250m, trackedMovement.Quantity);
        Assert.Equal(1.250m, trackedMovement.BalanceAfter);
    }

    [Inv001SqlServerFact]
    public async Task OpeningBalanceBatchPersistsAtomicallyWithConsistentTimestampAndRollsBackOnFailure()
    {
        var stamp = new DateTimeOffset(2026, 12, 20, 11, 15, 30, TimeSpan.Zero);
        var clock = new MutableTimeProvider(stamp);
        await using var provider = await CreateValidatedProviderAsync(clock);
        var fixture = await SeedCatalogAndUserAsync(provider, includeDefaultWarehouse: true, includeInactiveVariant: true);

        using var scope = provider.CreateScope();
        var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();

        // Reject batch containing an inactive variant — zero partial writes.
        var inactiveBatch = await inventory.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput(
                [
                    new OpeningBalanceLineInput(fixture.VariantAId, 5.125m),
                    new OpeningBalanceLineInput(fixture.InactiveVariantId!.Value, 2.000m)
                ],
                "Should roll back"),
            fixture.UserId);
        Assert.Equal(InventoryOutcome.ValidationFailed, inactiveBatch.Outcome);

        // Verify nothing was written.
        var balBefore = await inventory.GetVariantStockAsync(fixture.VariantAId);
        Assert.Equal(0m, balBefore.Value!.QuantityOnHand);

        // Valid multi-SKU batch persists atomically with identical timestamp.
        var batchResult = await inventory.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput(
                [
                    new OpeningBalanceLineInput(fixture.VariantAId, 10.375m),
                    new OpeningBalanceLineInput(fixture.VariantBId, 4.500m)
                ],
                "Initial stock"),
            fixture.UserId);
        Assert.Equal(InventoryOutcome.Succeeded, batchResult.Outcome);

        var details = await inventory.GetOpeningBalanceBatchAsync(batchResult.Value);
        Assert.Equal(InventoryOutcome.Succeeded, details.Outcome);
        Assert.Equal(stamp, details.Value!.PostedAtUtc);
        Assert.Equal(2, details.Value.LineCount);
        Assert.Equal(14.875m, details.Value.TotalUnits);
        Assert.All(details.Value.Movements, m => Assert.Equal(stamp, m.OccurredAtUtc));

        using (var verifyScope = provider.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var balances = await db.StockBalances.AsNoTracking()
                .Where(b => b.ProductVariantId == fixture.VariantAId || b.ProductVariantId == fixture.VariantBId)
                .ToListAsync();
            Assert.Equal(2, balances.Count);
            Assert.All(balances, b => Assert.Equal(stamp, b.UpdatedAtUtc));
        }

        // Repeat Opening Balance for VariantA (combined with a fresh SKU if we had one) must reject entire batch.
        var repeatBatch = await inventory.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput(
                [new OpeningBalanceLineInput(fixture.VariantAId, 1.000m)],
                "Duplicate attempt"),
            fixture.UserId);
        Assert.Equal(InventoryOutcome.Conflict, repeatBatch.Outcome);

        var balAfter = await inventory.GetVariantStockAsync(fixture.VariantAId);
        Assert.Equal(10.375m, balAfter.Value!.QuantityOnHand);
    }

    [Inv001SqlServerFact]
    public async Task ManualAdjustmentPreservesSkuSnapshotDerivesProductIdAndRejectsNegativeStock()
    {
        var stamp1 = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var clock = new MutableTimeProvider(stamp1);
        await using var provider = await CreateValidatedProviderAsync(clock);
        var fixture = await SeedCatalogAndUserAsync(provider, includeDefaultWarehouse: true);

        using var scope = provider.CreateScope();
        var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();

        // Mismatched ProductId must be rejected.
        var mismatch = await inventory.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(fixture.VariantAId, StockMovementDirection.Increase, 2m, "Test mismatch", ProductId: Guid.NewGuid()),
            fixture.UserId);
        Assert.Equal(InventoryOutcome.ValidationFailed, mismatch.Outcome);
        Assert.Equal("ProductVariantMismatch", Assert.Single(mismatch.Errors!).Code);

        // Increase with original SKU.
        var inc = await inventory.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(fixture.VariantAId, StockMovementDirection.Increase, 7.500m, "Count correction"),
            fixture.UserId);
        Assert.Equal(InventoryOutcome.Succeeded, inc.Outcome);

        // Rename SKU in Catalog via ChangeVariantSku (Product.Id and ProductVariant.Id remain unchanged).
        var renamedSku = $"{fixture.SkuA}-RENAMED";
        var renameResult = await catalog.UpdateVariantAsync(new UpdateVariantInput(
            fixture.ProductId,
            fixture.VariantAId,
            renamedSku,
            150m,
            null,
            "M",
            "Blue"));
        Assert.Equal(CatalogOutcome.Succeeded, renameResult.Outcome);

        // Decrease exceeding available stock must fail with exact available quantity.
        var tooMuch = await inventory.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(fixture.VariantAId, StockMovementDirection.Decrease, 8.000m, "Too large"),
            fixture.UserId);
        Assert.Equal(InventoryOutcome.InsufficientStock, tooMuch.Outcome);
        var err = Assert.Single(tooMuch.Errors!);
        Assert.Equal(8.000m, err.RequestedQuantity);
        Assert.Equal(7.500m, err.AvailableQuantity);
        Assert.Equal(renamedSku, err.Sku);

        // Movement ledger must preserve original SkuSnapshot while exposing live CurrentSku.
        var ledger = await inventory.SearchMovementsAsync(new StockMovementSearchCriteria(ProductVariantId: fixture.VariantAId));
        Assert.Equal(InventoryOutcome.Succeeded, ledger.Outcome);
        var movement = Assert.Single(ledger.Value!.Items);
        Assert.Equal(fixture.SkuA, movement.SkuSnapshot);
        Assert.Equal(renamedSku, movement.CurrentSku);
        Assert.Equal(fixture.ProductId, movement.ProductId);
        Assert.Equal(stamp1, movement.OccurredAtUtc);
    }

    [Inv001SqlServerFact]
    public async Task ConcurrentStockOutAllowsOnlyOneSuccessAndNeverGoesNegative()
    {
        await using var provider = await CreateValidatedProviderAsync(new MutableTimeProvider(new DateTimeOffset(2026, 12, 20, 13, 0, 0, TimeSpan.Zero)));
        var fixture = await SeedCatalogAndUserAsync(provider, includeDefaultWarehouse: true);

        using (var setupScope = provider.CreateScope())
        {
            var inv = setupScope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            var init = await inv.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(fixture.VariantAId, StockMovementDirection.Increase, 5.000m, "Seed stock"),
                fixture.UserId);
            Assert.Equal(InventoryOutcome.Succeeded, init.Outcome);
        }

        // Fire 4 concurrent decreases of 4.000 each against 5.000 available.
        var tasks = Enumerable.Range(0, 4).Select(async i =>
        {
            using var scope = provider.CreateScope();
            var inv = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            return await inv.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(fixture.VariantAId, StockMovementDirection.Decrease, 4.000m, $"Concurrent out {i}"),
                fixture.UserId);
        }).ToArray();

        var results = await Task.WhenAll(tasks);

        Assert.Equal(1, results.Count(r => r.Outcome == InventoryOutcome.Succeeded));
        Assert.Equal(3, results.Count(r => r.Outcome == InventoryOutcome.InsufficientStock));

        using var verifyScope = provider.CreateScope();
        var verifyInv = verifyScope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
        var finalStock = await verifyInv.GetVariantStockAsync(fixture.VariantAId);
        Assert.Equal(1.000m, finalStock.Value!.QuantityOnHand);
    }

    [Inv001SqlServerFact]
    public async Task ConcurrentFirstTimeBalanceInsertAndOpeningBalanceSerializeCleanly()
    {
        await using var provider = await CreateValidatedProviderAsync(new MutableTimeProvider(new DateTimeOffset(2026, 12, 20, 14, 0, 0, TimeSpan.Zero)));
        var fixture = await SeedCatalogAndUserAsync(provider, includeDefaultWarehouse: true);

        // Concurrent manual increases on a brand-new SKU with no StockBalance row yet.
        var incTasks = Enumerable.Range(0, 4).Select(async i =>
        {
            using var scope = provider.CreateScope();
            var inv = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            return await inv.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(fixture.VariantAId, StockMovementDirection.Increase, 1.250m, $"First insert {i}"),
                fixture.UserId);
        }).ToArray();

        var incResults = await Task.WhenAll(incTasks);
        Assert.All(incResults, r => Assert.Equal(InventoryOutcome.Succeeded, r.Outcome));

        // Concurrent opening balances on VariantB (uninitialized SKU) -> exactly one succeeds.
        var obTasks = Enumerable.Range(0, 4).Select(async i =>
        {
            using var scope = provider.CreateScope();
            var inv = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            return await inv.PostOpeningBalanceBatchAsync(
                new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(fixture.VariantBId, 3.000m)], $"OB race {i}"),
                fixture.UserId);
        }).ToArray();

        var obResults = await Task.WhenAll(obTasks);
        Assert.Equal(1, obResults.Count(r => r.Outcome == InventoryOutcome.Succeeded));
        Assert.Equal(3, obResults.Count(r => r.Outcome == InventoryOutcome.Conflict));

        using var verifyScope = provider.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var balA = await db.StockBalances.AsNoTracking().SingleAsync(b => b.ProductVariantId == fixture.VariantAId);
        Assert.Equal(5.000m, balA.QuantityOnHand);
        var balB = await db.StockBalances.AsNoTracking().SingleAsync(b => b.ProductVariantId == fixture.VariantBId);
        Assert.Equal(3.000m, balB.QuantityOnHand);
    }

    [Inv001SqlServerFact]
    public async Task HeldVariantAppLockCausesCleanAbortWithNoPartialWrites()
    {
        var connectionString = Inv001SqlServerFactAttribute.RequireApprovedConnectionString();
        await using var provider = await CreateValidatedProviderAsync(new MutableTimeProvider(new DateTimeOffset(2026, 12, 20, 15, 0, 0, TimeSpan.Zero)));
        var fixture = await SeedCatalogAndUserAsync(provider, includeDefaultWarehouse: true);

        // Hold the exact exclusive transaction-owned sp_getapplock resource used by InventoryStore.
        var resource = $"ClothingStoreERP:Inventory:Balance:{fixture.WarehouseId:N}:{fixture.VariantAId:N}";
        await using var lockConn = new SqlConnection(connectionString);
        await lockConn.OpenAsync();
        await using var lockTx = (SqlTransaction)await lockConn.BeginTransactionAsync();
        await using (var lockCmd = lockConn.CreateCommand())
        {
            lockCmd.Transaction = lockTx;
            lockCmd.CommandText = """
                DECLARE @r int;
                EXEC @r = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
                SELECT @r;
                """;
            lockCmd.Parameters.Add(new SqlParameter("@res", resource));
            var acquired = (int)(await lockCmd.ExecuteScalarAsync())!;
            Assert.True(acquired >= 0);
        }

        // Attempt adjustment while lock is held, cancelling quickly to verify clean rollback.
        using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(250)))
        using (var scope = provider.CreateScope())
        {
            var inv = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            var blocked = await inv.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(fixture.VariantAId, StockMovementDirection.Increase, 2.000m, "Blocked by lock"),
                fixture.UserId,
                cts.Token);
            // SqlClient raises SqlException ("Operation cancelled by user") during sp_getapplock wait,
            // which InventoryStore rolls back safely and reports as Cancelled or Failure with zero writes.
            Assert.Contains(blocked.Outcome, new[] { InventoryOutcome.Cancelled, InventoryOutcome.Failure });
        }

        // Verify zero balance/movement was written.
        using (var verifyScope = provider.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.StockBalances.AnyAsync(b => b.ProductVariantId == fixture.VariantAId));
            Assert.False(await db.StockMovements.AnyAsync(m => m.ProductVariantId == fixture.VariantAId));
        }

        await lockTx.RollbackAsync();

        // After lock release, adjustment succeeds cleanly.
        using (var retryScope = provider.CreateScope())
        {
            var inv = retryScope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            var ok = await inv.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(fixture.VariantAId, StockMovementDirection.Increase, 2.000m, "After lock release"),
                fixture.UserId);
            Assert.Equal(InventoryOutcome.Succeeded, ok.Outcome);
        }
    }

    [Inv001SqlServerFact]
    public async Task StocktakeDetectsDriftSupportsRefreshRecountAndRetainsZeroVarianceLines()
    {
        var stampStart = new DateTimeOffset(2026, 12, 20, 16, 0, 0, TimeSpan.Zero);
        var stampPost = stampStart.AddMinutes(15);
        var clock = new MutableTimeProvider(stampStart);
        await using var provider = await CreateValidatedProviderAsync(clock);
        var fixture = await SeedCatalogAndUserAsync(provider, includeDefaultWarehouse: true);

        using var scope = provider.CreateScope();
        var inv = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();

        // Seed VariantA = 10.000, VariantB = 5.000.
        Assert.Equal(InventoryOutcome.Succeeded, (await inv.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(fixture.VariantAId, StockMovementDirection.Increase, 10.000m, "Seed A"), fixture.UserId)).Outcome);
        Assert.Equal(InventoryOutcome.Succeeded, (await inv.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(fixture.VariantBId, StockMovementDirection.Increase, 5.000m, "Seed B"), fixture.UserId)).Outcome);

        // Create subset draft containing both variants.
        var draftResult = await inv.CreateStocktakeDraftAsync(
            new CreateStocktakeInput(StocktakeScopeType.Subset, ProductIds: [fixture.ProductId], Notes: "Drift test"),
            fixture.UserId);
        Assert.Equal(InventoryOutcome.Succeeded, draftResult.Outcome);
        var sessionId = draftResult.Value;

        // Enter physical counts matching initial snapshot for B, surplus for A.
        Assert.Equal(InventoryOutcome.Succeeded, (await inv.SaveStocktakeCountsAsync(
            new SaveStocktakeCountsInput(sessionId,
            [
                new StocktakeCountLineInput(fixture.VariantAId, 11.500m),
                new StocktakeCountLineInput(fixture.VariantBId, 5.000m)
            ]))).Outcome);

        // Mutate VariantA balance AFTER snapshot capture to cause drift (10 -> 8).
        Assert.Equal(InventoryOutcome.Succeeded, (await inv.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(fixture.VariantAId, StockMovementDirection.Decrease, 2.000m, "Intervening move"), fixture.UserId)).Outcome);

        // Posting must fail with StocktakeBalanceDrifted reporting captured=10, live=8.
        clock.SetUtcNow(stampPost);
        var drifted = await inv.PostStocktakeAsync(sessionId, fixture.UserId);
        Assert.Equal(InventoryOutcome.Conflict, drifted.Outcome);
        var driftErr = Assert.Single(drifted.Errors!);
        Assert.Equal("StocktakeBalanceDrifted", driftErr.Code);
        Assert.Equal(fixture.SkuA, driftErr.Sku);
        Assert.Equal(10.000m, driftErr.CapturedQuantity);
        Assert.Equal(8.000m, driftErr.AvailableQuantity);

        // Refresh snapshots, recount A to 9.250 (+1.250 variance) and B to 5.000 (0 variance).
        Assert.Equal(InventoryOutcome.Succeeded, (await inv.RefreshStocktakeSnapshotsAsync(sessionId)).Outcome);
        Assert.Equal(InventoryOutcome.Succeeded, (await inv.SaveStocktakeCountsAsync(
            new SaveStocktakeCountsInput(sessionId,
            [
                new StocktakeCountLineInput(fixture.VariantAId, 9.250m),
                new StocktakeCountLineInput(fixture.VariantBId, 5.000m)
            ]))).Outcome);

        var posted = await inv.PostStocktakeAsync(sessionId, fixture.UserId);
        Assert.Equal(InventoryOutcome.Succeeded, posted.Outcome);

        var session = (await inv.GetStocktakeSessionAsync(sessionId)).Value!;
        Assert.Equal(StocktakeStatus.Posted, session.Status);
        Assert.Equal(stampPost, session.PostedAtUtc);

        var lineA = session.Lines.Single(l => l.ProductVariantId == fixture.VariantAId);
        var lineB = session.Lines.Single(l => l.ProductVariantId == fixture.VariantBId);
        Assert.NotNull(lineA.AdjustmentMovementId);
        Assert.Null(lineB.AdjustmentMovementId);

        // Verify Product-level totals: System = 13.000, Physical = 14.250, Variance = +1.250.
        var total = Assert.Single(session.ProductTotals);
        Assert.Equal(13.000m, total.SystemQuantityTotal);
        Assert.Equal(14.250m, total.PhysicalQuantityTotal);
        Assert.Equal(1.250m, total.VarianceQuantityTotal);

        // Verify balance A updated to 9.250 and variance movement carries stampPost.
        var balA = (await inv.GetVariantStockAsync(fixture.VariantAId)).Value!;
        Assert.Equal(9.250m, balA.QuantityOnHand);
        Assert.Equal(stampPost, balA.UpdatedAtUtc);
    }

    private static async Task<ServiceProvider> CreateValidatedProviderAsync(TimeProvider timeProvider)
    {
        var connectionString = Inv001SqlServerFactAttribute.RequireApprovedConnectionString();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(timeProvider);
        services.AddInfrastructure(connectionString);
        var provider = services.BuildServiceProvider();

        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Inv001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        return provider;
    }

    private static async Task<TestFixture> SeedCatalogAndUserAsync(
        ServiceProvider provider,
        bool includeDefaultWarehouse,
        bool includeInactiveVariant = false)
    {
        var suffix = Guid.NewGuid().ToString("N");
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (includeDefaultWarehouse)
        {
            var workflow = scope.ServiceProvider.GetRequiredService<IDefaultWarehouseSetupWorkflow>();
            await workflow.ProvisionAsync();
        }

        var warehouse = await db.Warehouses.AsNoTracking().SingleAsync(w => w.IsDefault && w.IsActive);

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = $"inv_test_{suffix[..10]}",
            Email = $"inv_{suffix[..10]}@example.test",
            IsActive = true
        };
        var userResult = await userManager.CreateAsync(user, "InvTest!123456");
        Assert.True(userResult.Succeeded, string.Join("; ", userResult.Errors.Select(e => e.Description)));

        var cat = await catalog.CreateCategoryAsync($"InvCat-{suffix}");
        Assert.Equal(CatalogOutcome.Succeeded, cat.Outcome);

        var baseUnitId = await ClothingStoreERP.IntegrationTests.Catalog.CatalogTestBaseUnit.EnsureActiveUnitIdAsync(catalog);
        var skuA = $"INV-A-{suffix[..10]}";
        var skuB = $"INV-B-{suffix[..10]}";
        var variants = new List<CreateVariantInput>
        {
            new(skuA, 150m, null, "M", "Blue", BaseUnitId: baseUnitId),
            new(skuB, 175m, null, "L", "Black", BaseUnitId: baseUnitId)
        };
        string? inactiveSku = null;
        if (includeInactiveVariant)
        {
            inactiveSku = $"INV-X-{suffix[..10]}";
            variants.Add(new CreateVariantInput(inactiveSku, 100m, null, "S", "Gray", BaseUnitId: baseUnitId));
        }

        var prod = await catalog.CreateProductAsync(new CreateProductInput($"InvProd-{suffix[..10]}", cat.Value, "Test", null, variants));
        Assert.Equal(CatalogOutcome.Succeeded, prod.Outcome);

        var persisted = await db.ProductVariants.AsNoTracking()
            .Where(v => EF.Property<Guid>(v, "ProductId") == prod.Value)
            .ToListAsync();

        var variantA = persisted.Single(v => v.Sku == skuA);
        var variantB = persisted.Single(v => v.Sku == skuB);
        Guid? inactiveVariantId = null;
        if (inactiveSku is not null)
        {
            var inactive = persisted.Single(v => v.Sku == inactiveSku);
            inactiveVariantId = inactive.Id;
            var deactivate = await catalog.DeactivateVariantAsync(prod.Value, inactive.Id);
            Assert.Equal(CatalogOutcome.Succeeded, deactivate.Outcome);
        }

        return new TestFixture(suffix, warehouse.Id, user.Id, prod.Value, variantA.Id, variantB.Id, inactiveVariantId, skuA, skuB);
    }

    private static SqlException? FindSqlException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            if (current is SqlException sqlException)
            {
                return sqlException;
            }
        }

        return null;
    }

    private sealed record TestFixture(
        string Suffix,
        Guid WarehouseId,
        string UserId,
        Guid ProductId,
        Guid VariantAId,
        Guid VariantBId,
        Guid? InactiveVariantId,
        string SkuA,
        string SkuB);
}
