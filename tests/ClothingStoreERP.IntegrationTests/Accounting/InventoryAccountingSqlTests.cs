using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Accounting;

[Collection(Acc001SqlTestCollection.Name)]
public sealed class InventoryAccountingSqlTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);
    private static readonly DateTimeOffset DefaultClockUtc = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly CutoverDate = new(2026, 1, 1);

    private readonly Acc001WebApplicationFactory _factory;

    public InventoryAccountingSqlTests(Acc001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    private sealed class PeriodSnapshot
    {
        public Guid Id { get; init; }
        public int Status { get; init; }
        public DateTimeOffset? ClosedAtUtc { get; init; }
        public string? ClosedByUserId { get; init; }
        public DateTimeOffset? ReopenedAtUtc { get; init; }
        public string? ReopenedByUserId { get; init; }
        public string? LastReopenReason { get; init; }
    }

    private sealed class TestFixtureTracker
    {
        public string Tag { get; } = Guid.NewGuid().ToString("N")[..8];
        public Guid WarehouseId { get; set; }
        public List<Guid> CategoryIds { get; } = [];
        public List<Guid> ProductIds { get; } = [];
        public List<Guid> VariantIds { get; } = [];
        public List<Guid> OpeningBalanceBatchIds { get; } = [];
        public List<Guid> StocktakeSessionIds { get; } = [];
        public List<Guid> ExtraStockMovementIds { get; } = [];
        public List<Guid> JournalEntryIds { get; } = [];
        public List<Guid> OpeningBalanceRecordIds { get; } = [];
        public List<Guid> PeriodAuditLogIds { get; } = [];
        public int? PreTestSequenceLastNumber { get; set; }
        public PeriodSnapshot? PeriodToRestore { get; set; }
        public (Guid MappingId, Guid OriginalAccountId)? MappingToRestore { get; set; }
        public bool OriginalPurchasingFlag { get; set; }
        public bool OriginalSalesFlag { get; set; }
        public bool OriginalInventoryFlag { get; set; }
        public DateOnly? OriginalCutoverDate { get; set; }
    }

    [Acc001SqlServerFact]
    public async Task ScenarioA_OpeningBalanceOwnershipAndSymmetricGuardWorkEndToEnd()
    {
        var (adminId, warehouseId) = await VerifyBaselineAndResolveContextAsync();
        var tracker = new TestFixtureTracker { WarehouseId = warehouseId };
        _factory.Clock.SetUtcNow(DefaultClockUtc);

        try
        {
            await CaptureBaselineAsync(tracker);
            var (_, _, variantId) = await CreateTestProductAsync(tracker, "OB");

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

            await SetInventoryFlagAsync(db, true);

            // 1. Pre-cutover (2025-12-31 < 2026-01-01): creates operational batch, ZERO GL entry.
            _factory.Clock.SetUtcNow(new DateTimeOffset(2025, 12, 31, 10, 0, 0, TimeSpan.Zero));
            var preBatchRes = await inventory.PostOpeningBalanceBatchAsync(
                new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(variantId, 5m, TotalValue: 500m)]),
                adminId);
            Assert.Equal(InventoryOutcome.Succeeded, preBatchRes.Outcome);
            tracker.OpeningBalanceBatchIds.Add(preBatchRes.Value);
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == preBatchRes.Value));
            var preBal = await db.StockBalances.AsNoTracking()
                .SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == variantId);
            Assert.Equal(5m, preBal.QuantityOnHand);
            Assert.Equal(500m, preBal.RemainingValue);

            // 2. At cutover (2026-01-01 == 2026-01-01): rejected with OpeningBalanceOwnedByAccounting; zero writes.
            _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero));
            var (_, _, atVarId) = await CreateTestProductAsync(tracker, "OBAT");
            var atCutoverRes = await inventory.PostOpeningBalanceBatchAsync(
                new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(atVarId, 2m, TotalValue: 200m)]),
                adminId);
            Assert.Equal(InventoryOutcome.Conflict, atCutoverRes.Outcome);
            Assert.Contains(atCutoverRes.Errors!, e => e.Code == "OpeningBalanceOwnedByAccounting");
            Assert.False(await db.StockBalances.AsNoTracking().AnyAsync(b => b.ProductVariantId == atVarId));
            Assert.False(await db.StockMovements.AsNoTracking().AnyAsync(m => m.ProductVariantId == atVarId));

            // 3. Post-cutover (2026-12-22 > 2026-01-01): unconditionally rejected even with NO Accounting Inventory opening balance.
            _factory.Clock.SetUtcNow(DefaultClockUtc);
            var (_, _, postVarId) = await CreateTestProductAsync(tracker, "OBPOST");
            Assert.False(await db.OpeningBalanceRecords.AsNoTracking()
                .AnyAsync(r => r.SubledgerType == OpeningBalanceSubledgerType.Inventory));
            var postCutoverRes = await inventory.PostOpeningBalanceBatchAsync(
                new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(postVarId, 3m, TotalValue: 300m)]),
                adminId);
            Assert.Equal(InventoryOutcome.Conflict, postCutoverRes.Outcome);
            Assert.Contains(postCutoverRes.Errors!, e => e.Code == "OpeningBalanceNotAllowedAfterCutover");
            Assert.False(await db.StockBalances.AsNoTracking().AnyAsync(b => b.ProductVariantId == postVarId));

            // 4. AccountingStore rejects non-warehouse ReferenceEntityId for Inventory subledger lines.
            var badRefRes = await accounting.PostOpeningBalancesAsync(
                new PostOpeningBalancesInput(
                    new DateOnly(2026, 2, 1),
                    $"BadRef-{tracker.Tag}",
                    [
                        new(null, AccountingMappingKeys.Inventory, 500m, 0m, OpeningBalanceSubledgerType.Inventory, Guid.NewGuid()),
                        new(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 500m, OpeningBalanceSubledgerType.GeneralLedger)
                    ]),
                adminId);
            Assert.Equal(AccountingOutcome.Conflict, badRefRes.Outcome);
            Assert.Contains(badRefRes.Errors!, e => e.Code == "InvalidInventoryOpeningBalanceReference");

            // 5. Ambiguous/legacy Inventory OpeningBalanceRecord (non-warehouse GUID) fails closed.
            var baselineJeId = await db.JournalEntries.AsNoTracking()
                .Where(e => e.EntryType == JournalEntryType.OpeningBalance)
                .Select(e => e.Id)
                .FirstAsync();
            var legacyObRecId = Guid.NewGuid();
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO OpeningBalanceRecords (Id, SubledgerType, ReferenceEntityId, CutoverDate, JournalEntryId, Amount, CreatedAtUtc, CreatedByUserId)
                VALUES (@id, 4, @ref, '2026-02-01', @je, 100.00, @ts, @uid);
                """,
                new SqlParameter("@id", legacyObRecId),
                new SqlParameter("@ref", Guid.NewGuid()),
                new SqlParameter("@je", baselineJeId),
                new SqlParameter("@ts", DefaultClockUtc),
                new SqlParameter("@uid", adminId));
            tracker.OpeningBalanceRecordIds.Add(legacyObRecId);

            var ambiguousRes = await accounting.PostOpeningBalancesAsync(
                new PostOpeningBalancesInput(
                    new DateOnly(2026, 2, 1),
                    $"AmbRef-{tracker.Tag}",
                    [
                        new(null, AccountingMappingKeys.Inventory, 500m, 0m, OpeningBalanceSubledgerType.Inventory, warehouseId),
                        new(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 500m, OpeningBalanceSubledgerType.GeneralLedger)
                    ]),
                adminId);
            Assert.Equal(AccountingOutcome.Conflict, ambiguousRes.Outcome);
            Assert.Contains(ambiguousRes.Errors!, e => e.Code == "OpeningBalanceOwnershipAmbiguous");

            await db.Database.ExecuteSqlRawAsync("DELETE FROM OpeningBalanceRecords WHERE Id = @id;", new SqlParameter("@id", legacyObRecId));
            tracker.OpeningBalanceRecordIds.Remove(legacyObRecId);

            // 6. Existing posted Inventory OpeningBalanceBatch JE blocks Accounting cutover Inventory posting.
            var fakeBatchJeId = Guid.NewGuid();
            var fakeBatchDocId = Guid.NewGuid();
            var periodFebId = await db.AccountingPeriods.AsNoTracking()
                .Where(p => p.FiscalYear == 2026 && p.Month == 2)
                .Select(p => p.Id)
                .SingleAsync();
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO JournalEntries (
                    Id, EntryNumber, EntryDate, FiscalYear, AccountingPeriodId, Currency, EntryType, Status,
                    Description, TotalDebit, TotalCredit, SourceModule, SourceDocumentType, SourceDocumentId,
                    SourceDocumentNumber, PostingKey, DiscountPostingRole, IsReversal, CreatedAtUtc, CreatedByUserId, PostedAtUtc, PostedByUserId)
                VALUES (
                    @id, @num, '2026-02-01', 2026, @period, 'EGP', 3, 2,
                    'Synthetic OB batch JE', 500.00, 500.00, 'Inventory', 'OpeningBalanceBatch', @docId,
                    @docNum, 'OpeningBalancePost', 0, 0, @ts, @uid, @ts, @uid);
                """,
                new SqlParameter("@id", fakeBatchJeId),
                new SqlParameter("@num", $"JE-2026-9{tracker.Tag[..5]}"),
                new SqlParameter("@period", periodFebId),
                new SqlParameter("@docId", fakeBatchDocId),
                new SqlParameter("@docNum", $"OB-SYNTH-{tracker.Tag}"),
                new SqlParameter("@ts", DefaultClockUtc),
                new SqlParameter("@uid", adminId));
            tracker.JournalEntryIds.Add(fakeBatchJeId);

            var blockedByBatchJe = await accounting.PostOpeningBalancesAsync(
                new PostOpeningBalancesInput(
                    new DateOnly(2026, 2, 1),
                    $"BlockedByBatch-{tracker.Tag}",
                    [
                        new(null, AccountingMappingKeys.Inventory, 500m, 0m, OpeningBalanceSubledgerType.Inventory, warehouseId),
                        new(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 500m, OpeningBalanceSubledgerType.GeneralLedger)
                    ]),
                adminId);
            Assert.Equal(AccountingOutcome.Conflict, blockedByBatchJe.Outcome);
            Assert.Contains(blockedByBatchJe.Errors!, e => e.Code == "InventoryOpeningBalanceAlreadyPostedInGl");

            await db.Database.ExecuteSqlRawAsync("DELETE FROM JournalEntries WHERE Id = @id;", new SqlParameter("@id", fakeBatchJeId));
            tracker.JournalEntryIds.Remove(fakeBatchJeId);

            // 7. Pre-cutover GL-less batch does NOT block legitimate Accounting cutover posting!
            var legitRes = await accounting.PostOpeningBalancesAsync(
                new PostOpeningBalancesInput(
                    new DateOnly(2026, 2, 1),
                    $"LegitInvOB-{tracker.Tag}",
                    [
                        new(null, AccountingMappingKeys.Inventory, 500m, 0m, OpeningBalanceSubledgerType.Inventory, warehouseId),
                        new(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 500m, OpeningBalanceSubledgerType.GeneralLedger)
                    ]),
                adminId);
            Assert.Equal(AccountingOutcome.Succeeded, legitRes.Outcome);
            tracker.JournalEntryIds.Add(legitRes.Value);
            tracker.OpeningBalanceRecordIds.AddRange(await db.OpeningBalanceRecords.AsNoTracking()
                .Where(r => r.JournalEntryId == legitRes.Value)
                .Select(r => r.Id)
                .ToListAsync());

            var obJe = await db.JournalEntries.Include(e => e.Lines).AsNoTracking().SingleAsync(e => e.Id == legitRes.Value);
            Assert.Equal(500m, GetLineAmount(obJe, "1130", debit: true));
            Assert.Equal(500m, GetLineAmount(obJe, "3900", debit: false));

            // 8. Cross-cutover duplicate Inventory subledger reference (2026-03-01, same warehouseId) is rejected.
            var crossDupRes = await accounting.PostOpeningBalancesAsync(
                new PostOpeningBalancesInput(
                    new DateOnly(2026, 3, 1),
                    $"CrossDup-{tracker.Tag}",
                    [
                        new(null, AccountingMappingKeys.Inventory, 100m, 0m, OpeningBalanceSubledgerType.Inventory, warehouseId),
                        new(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 100m, OpeningBalanceSubledgerType.GeneralLedger)
                    ]),
                adminId);
            Assert.Equal(AccountingOutcome.Conflict, crossDupRes.Outcome);
            Assert.Contains(crossDupRes.Errors!, e => e.Code == "DuplicateOpeningBalanceSubledgerReference");

            // 9. Existing Accounting OpeningBalance JE touching 1130 blocks GL-tagged duplicate on another date (2026-04-01).
            var glDupRes = await accounting.PostOpeningBalancesAsync(
                new PostOpeningBalancesInput(
                    new DateOnly(2026, 4, 1),
                    $"GlDupInv-{tracker.Tag}",
                    [
                        new(null, AccountingMappingKeys.Inventory, 100m, 0m, OpeningBalanceSubledgerType.GeneralLedger),
                        new(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 100m, OpeningBalanceSubledgerType.GeneralLedger)
                    ]),
                adminId);
            Assert.Equal(AccountingOutcome.Conflict, glDupRes.Outcome);
            Assert.Contains(glDupRes.Errors!, e => e.Code == "DuplicateInventoryOpeningBalance");
        }
        finally
        {
            _factory.Clock.SetUtcNow(DefaultClockUtc);
            await RestoreAndCleanupAsync(tracker);
        }
    }

    [Acc001SqlServerFact]
    public async Task ScenarioB_ManualAdjustmentsPostCorrectJournalsAndReconcileGl1130()
    {
        var (adminId, warehouseId) = await VerifyBaselineAndResolveContextAsync();
        var tracker = new TestFixtureTracker { WarehouseId = warehouseId };
        _factory.Clock.SetUtcNow(DefaultClockUtc);

        try
        {
            await CaptureBaselineAsync(tracker);
            var (_, _, variantId) = await CreateTestProductAsync(tracker, "MADJ");

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

            await SetInventoryFlagAsync(db, true);
            var beforeRecon = await GetInventoryReconAsync(accounting, Today);

            // 1. Increase 10 units @ TotalValue 500.00 -> Dr 1130 / Cr 5220 (MWAC 50.00)
            var inc1 = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(variantId, StockMovementDirection.Increase, 10m, $"Inc1-{tracker.Tag}", TotalValue: 500m),
                adminId);
            Assert.Equal(InventoryOutcome.Succeeded, inc1.Outcome);
            var jeInc1 = await GetSingleJeForSourceAsync(db, "ManualAdjustment", inc1.Value);
            tracker.JournalEntryIds.Add(jeInc1.Id);
            Assert.Equal(500m, GetLineAmount(jeInc1, "1130", debit: true));
            Assert.Equal(500m, GetLineAmount(jeInc1, "5220", debit: false));

            // 2. Increase 5 units @ TotalValue 400.00 -> 15 units, 900.00, MWAC 60.00
            var inc2 = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(variantId, StockMovementDirection.Increase, 5m, $"Inc2-{tracker.Tag}", TotalValue: 400m),
                adminId);
            Assert.Equal(InventoryOutcome.Succeeded, inc2.Outcome);
            var jeInc2 = await GetSingleJeForSourceAsync(db, "ManualAdjustment", inc2.Value);
            tracker.JournalEntryIds.Add(jeInc2.Id);
            Assert.Equal(400m, GetLineAmount(jeInc2, "1130", debit: true));
            Assert.Equal(400m, GetLineAmount(jeInc2, "5220", debit: false));

            var bal15 = await db.StockBalances.AsNoTracking().SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == variantId);
            Assert.Equal(15m, bal15.QuantityOnHand);
            Assert.Equal(900m, bal15.RemainingValue);
            Assert.Equal(60m, bal15.CurrentUnitCost);

            // 3. Decrease Shortage (default) 3 units -> Dr 5210 / Cr 1130 (180.00) -> 12 units, 720.00
            var sh = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(variantId, StockMovementDirection.Decrease, 3m, $"Short-{tracker.Tag}"),
                adminId);
            Assert.Equal(InventoryOutcome.Succeeded, sh.Outcome);
            var jeSh = await GetSingleJeForSourceAsync(db, "ManualAdjustment", sh.Value);
            tracker.JournalEntryIds.Add(jeSh.Id);
            Assert.Equal(180m, GetLineAmount(jeSh, "5210", debit: true));
            Assert.Equal(180m, GetLineAmount(jeSh, "1130", debit: false));

            // 4. Decrease WriteOff 2 units -> Dr 5200 / Cr 1130 (120.00) -> 10 units, 600.00
            var wo = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(variantId, StockMovementDirection.Decrease, 2m, $"WriteOff-{tracker.Tag}", AdjustmentCategory: AdjustmentCategory.WriteOff),
                adminId);
            Assert.Equal(InventoryOutcome.Succeeded, wo.Outcome);
            var jeWo = await GetSingleJeForSourceAsync(db, "ManualAdjustment", wo.Value);
            tracker.JournalEntryIds.Add(jeWo.Id);
            Assert.Equal(120m, GetLineAmount(jeWo, "5200", debit: true));
            Assert.Equal(120m, GetLineAmount(jeWo, "1130", debit: false));

            // Assert incremental GL 1130 variance == 0.00 while 10 units / 600.00 remain.
            var midRecon = await GetInventoryReconAsync(accounting, Today);
            Assert.Equal(600m, midRecon.GlBalance - beforeRecon.GlBalance);
            Assert.Equal(600m, midRecon.SubledgerBalance - beforeRecon.SubledgerBalance);
            Assert.Equal(0.00m, midRecon.Variance - beforeRecon.Variance);

            // 5. Final decrease clearing 10 units -> Dr 5210 / Cr 1130 (600.00) -> 0 units, 0.00 value
            var clr = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(variantId, StockMovementDirection.Decrease, 10m, $"Clear-{tracker.Tag}"),
                adminId);
            Assert.Equal(InventoryOutcome.Succeeded, clr.Outcome);
            var jeClr = await GetSingleJeForSourceAsync(db, "ManualAdjustment", clr.Value);
            tracker.JournalEntryIds.Add(jeClr.Id);
            Assert.Equal(600m, GetLineAmount(jeClr, "5210", debit: true));
            Assert.Equal(600m, GetLineAmount(jeClr, "1130", debit: false));

            var balZero = await db.StockBalances.AsNoTracking().SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == variantId);
            Assert.Equal(0m, balZero.QuantityOnHand);
            Assert.Equal(0.00m, balZero.RemainingValue);

            var afterRecon = await GetInventoryReconAsync(accounting, Today);
            Assert.Equal(0.00m, afterRecon.GlBalance - beforeRecon.GlBalance);
            Assert.Equal(0.00m, afterRecon.SubledgerBalance - beforeRecon.SubledgerBalance);
            Assert.Equal(0.00m, afterRecon.Variance - beforeRecon.Variance);
        }
        finally
        {
            await RestoreAndCleanupAsync(tracker);
        }
    }

    [Acc001SqlServerFact]
    public async Task ScenarioC_StocktakePostingZeroSingleAndMixedSurplusShortageAndCancel()
    {
        var (adminId, warehouseId) = await VerifyBaselineAndResolveContextAsync();
        var tracker = new TestFixtureTracker { WarehouseId = warehouseId };
        _factory.Clock.SetUtcNow(DefaultClockUtc);

        try
        {
            await CaptureBaselineAsync(tracker);
            var (_, _, varA) = await CreateTestProductAsync(tracker, "STA");
            var (_, _, varB) = await CreateTestProductAsync(tracker, "STB");

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

            await SetInventoryFlagAsync(db, true);
            var beforeRecon = await GetInventoryReconAsync(accounting, Today);

            // Seed varA with 10 units / 500.00 (MWAC 50.00). varB stays at 0 stock.
            var seedA = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(varA, StockMovementDirection.Increase, 10m, $"SeedA-{tracker.Tag}", TotalValue: 500m), adminId);
            Assert.Equal(InventoryOutcome.Succeeded, seedA.Outcome);
            tracker.JournalEntryIds.Add((await GetSingleJeForSourceAsync(db, "ManualAdjustment", seedA.Value)).Id);

            // 1. Zero-variance stocktake -> 0 JEs.
            var sZero = (await inventory.CreateStocktakeDraftAsync(
                new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [varA]), adminId)).Value;
            tracker.StocktakeSessionIds.Add(sZero);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
                new SaveStocktakeCountsInput(sZero, [new StocktakeCountLineInput(varA, 10m)]))).Outcome);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.PostStocktakeAsync(sZero, adminId)).Outcome);
            Assert.Empty(await db.JournalEntries.AsNoTracking().Where(e => e.SourceDocumentId == sZero).ToListAsync());

            // 2. Surplus-only stocktake (zero-stock varB, 0 -> 3, TotalValue = 300.00) -> 1 JE (StocktakeSurplus).
            var sSurp = (await inventory.CreateStocktakeDraftAsync(
                new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [varB]), adminId)).Value;
            tracker.StocktakeSessionIds.Add(sSurp);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
                new SaveStocktakeCountsInput(sSurp, [new StocktakeCountLineInput(varB, 3m, TotalValue: 300m)]))).Outcome);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.PostStocktakeAsync(sSurp, adminId)).Outcome);
            var surpJes = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .Where(e => e.SourceDocumentId == sSurp).ToListAsync();
            var surpJe = Assert.Single(surpJes);
            tracker.JournalEntryIds.Add(surpJe.Id);
            Assert.Equal(InventoryPostingKeys.StocktakeSurplus, surpJe.PostingKey);
            Assert.Equal(300m, GetLineAmount(surpJe, "1130", debit: true));
            Assert.Equal(300m, GetLineAmount(surpJe, "5220", debit: false));

            // 3. Shortage-only stocktake (varA, 10 -> 8 @ MWAC 50 = 100.00) -> 1 JE (StocktakeShortage).
            var sShort = (await inventory.CreateStocktakeDraftAsync(
                new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [varA]), adminId)).Value;
            tracker.StocktakeSessionIds.Add(sShort);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
                new SaveStocktakeCountsInput(sShort, [new StocktakeCountLineInput(varA, 8m)]))).Outcome);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.PostStocktakeAsync(sShort, adminId)).Outcome);
            var shortJes = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .Where(e => e.SourceDocumentId == sShort).ToListAsync();
            var shortJe = Assert.Single(shortJes);
            tracker.JournalEntryIds.Add(shortJe.Id);
            Assert.Equal(InventoryPostingKeys.StocktakeShortage, shortJe.PostingKey);
            Assert.Equal(100m, GetLineAmount(shortJe, "5210", debit: true));
            Assert.Equal(100m, GetLineAmount(shortJe, "1130", debit: false));

            // 4. Mixed Surplus + Shortage (varA: 8 -> 6 shortage 100; varB: 3 -> 5 surplus 200) -> 2 JEs, same SourceDocumentId.
            var sMix = (await inventory.CreateStocktakeDraftAsync(
                new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [varA, varB]), adminId)).Value;
            tracker.StocktakeSessionIds.Add(sMix);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
                new SaveStocktakeCountsInput(sMix, [
                    new StocktakeCountLineInput(varA, 6m),
                    new StocktakeCountLineInput(varB, 5m)
                ]))).Outcome);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.PostStocktakeAsync(sMix, adminId)).Outcome);
            var mixJes = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .Where(e => e.SourceDocumentId == sMix).ToListAsync();
            Assert.Equal(2, mixJes.Count);
            tracker.JournalEntryIds.AddRange(mixJes.Select(j => j.Id));
            var mixSurp = mixJes.Single(j => j.PostingKey == InventoryPostingKeys.StocktakeSurplus);
            var mixShort = mixJes.Single(j => j.PostingKey == InventoryPostingKeys.StocktakeShortage);
            Assert.Equal(200m, GetLineAmount(mixSurp, "1130", debit: true));
            Assert.Equal(200m, GetLineAmount(mixSurp, "5220", debit: false));
            Assert.Equal(100m, GetLineAmount(mixShort, "5210", debit: true));
            Assert.Equal(100m, GetLineAmount(mixShort, "1130", debit: false));

            // 5. Draft cancellation creates zero GL posting.
            var sCancel = (await inventory.CreateStocktakeDraftAsync(
                new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [varA]), adminId)).Value;
            tracker.StocktakeSessionIds.Add(sCancel);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.CancelStocktakeAsync(sCancel, adminId)).Outcome);
            Assert.Empty(await db.JournalEntries.AsNoTracking().Where(e => e.SourceDocumentId == sCancel).ToListAsync());

            // GL 1130 delta = 500 + 300 - 100 + 200 - 100 = 800.00 (varA: 6*50=300, varB: 5*100=500)
            var afterRecon = await GetInventoryReconAsync(accounting, Today);
            Assert.Equal(800m, afterRecon.GlBalance - beforeRecon.GlBalance);
            Assert.Equal(800m, afterRecon.SubledgerBalance - beforeRecon.SubledgerBalance);
            Assert.Equal(0.00m, afterRecon.Variance - beforeRecon.Variance);
        }
        finally
        {
            await RestoreAndCleanupAsync(tracker);
        }
    }

    [Acc001SqlServerFact]
    public async Task ScenarioD_StocktakeConcurrency_ApproveVsApproveAndApproveVsCancel()
    {
        var (adminId, warehouseId) = await VerifyBaselineAndResolveContextAsync();
        var tracker = new TestFixtureTracker { WarehouseId = warehouseId };
        _factory.Clock.SetUtcNow(DefaultClockUtc);

        try
        {
            await CaptureBaselineAsync(tracker);
            var (_, _, varId) = await CreateTestProductAsync(tracker, "CONC");

            using (var setupScope = _factory.Services.CreateScope())
            {
                var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
                var inventory = setupScope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
                await SetInventoryFlagAsync(db, true);

                var seed = await inventory.PostManualAdjustmentAsync(
                    new ManualAdjustmentInput(varId, StockMovementDirection.Increase, 10m, $"SeedConc-{tracker.Tag}", TotalValue: 500m), adminId);
                Assert.Equal(InventoryOutcome.Succeeded, seed.Outcome);
                tracker.JournalEntryIds.Add((await GetSingleJeForSourceAsync(db, "ManualAdjustment", seed.Value)).Id);
            }

            // 1. Live SQL Server lock resource verification via sys.dm_tran_locks.
            Guid lockProbeSessionId;
            using (var probeScope = _factory.Services.CreateScope())
            {
                var inventory = probeScope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
                lockProbeSessionId = (await inventory.CreateStocktakeDraftAsync(
                    new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [varId]), adminId)).Value;
                tracker.StocktakeSessionIds.Add(lockProbeSessionId);
                Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
                    new SaveStocktakeCountsInput(lockProbeSessionId, [new StocktakeCountLineInput(varId, 10m)]))).Outcome);
            }

            var expectedResource = $"ClothingStoreERP:Inventory:Stocktake:{lockProbeSessionId:N}";
            var connStr = Acc001SqlServerFactAttribute.RequireApprovedConnectionString();
            await using (var lockConn = new SqlConnection(connStr))
            {
                await lockConn.OpenAsync();
                await using var tx = (SqlTransaction)await lockConn.BeginTransactionAsync();
                await using var cmd = lockConn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    DECLARE @r int;
                    EXEC @r = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
                    SELECT resource_description FROM sys.dm_tran_locks
                    WHERE resource_type = 'APPLICATION'
                      AND request_owner_type = 'TRANSACTION'
                      AND request_session_id = @@SPID;
                    """;
                cmd.Parameters.Add(new SqlParameter("@res", expectedResource));
                var observed = (string?)await cmd.ExecuteScalarAsync();
                Assert.NotNull(observed);
                Assert.Contains("ClothingStoreERP:Inventory", observed, StringComparison.OrdinalIgnoreCase);

                // Prove the exact full resource string is held exclusively by the first transaction (APPLOCK_TEST == 0 & sp_getapplock timeout == -1).
                await using var contenderConn = new SqlConnection(connStr);
                await contenderConn.OpenAsync();
                await using var cTx = (SqlTransaction)await contenderConn.BeginTransactionAsync();
                await using var testCmd = contenderConn.CreateCommand();
                testCmd.Transaction = cTx;
                testCmd.CommandText = "SELECT APPLOCK_TEST('public', @res, 'Exclusive', 'Transaction');";
                testCmd.Parameters.Add(new SqlParameter("@res", expectedResource));
                Assert.Equal(0, Convert.ToInt32(await testCmd.ExecuteScalarAsync()));

                await using var cCmd = contenderConn.CreateCommand();
                cCmd.Transaction = cTx;
                cCmd.CommandText = "DECLARE @r int; EXEC @r = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 100; SELECT @r;";
                cCmd.Parameters.Add(new SqlParameter("@res", expectedResource));
                Assert.Equal(-1, (int)(await cCmd.ExecuteScalarAsync())!);
                await cTx.RollbackAsync();
                await tx.RollbackAsync();
            }

            // 2. Concurrent Approve vs. Approve on zero-variance session (no StockBalance.RowVersion involved!).
            var approveRaceTasks = new[]
            {
                Task.Run(async () =>
                {
                    using var s = _factory.Services.CreateScope();
                    return await s.ServiceProvider.GetRequiredService<IInventoryUseCases>().PostStocktakeAsync(lockProbeSessionId, adminId);
                }),
                Task.Run(async () =>
                {
                    using var s = _factory.Services.CreateScope();
                    return await s.ServiceProvider.GetRequiredService<IInventoryUseCases>().PostStocktakeAsync(lockProbeSessionId, adminId);
                })
            };
            var approveRaceResults = await Task.WhenAll(approveRaceTasks);
            Assert.Single(approveRaceResults, r => r.Outcome == InventoryOutcome.Succeeded);
            var approveLoser = Assert.Single(approveRaceResults, r => r.Outcome == InventoryOutcome.Conflict);
            Assert.Contains(approveLoser.Errors!, e => e.Code == "StocktakeNotDraft");

            // 3. Concurrent Approve vs. Cancel on variance session (real GL impact if Approve wins).
            Guid raceCancelId;
            using (var setupScope = _factory.Services.CreateScope())
            {
                var inventory = setupScope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
                raceCancelId = (await inventory.CreateStocktakeDraftAsync(
                    new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [varId]), adminId)).Value;
                tracker.StocktakeSessionIds.Add(raceCancelId);
                Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
                    new SaveStocktakeCountsInput(raceCancelId, [new StocktakeCountLineInput(varId, 8m)]))).Outcome);
            }

            var postTask = Task.Run(async () =>
            {
                using var s = _factory.Services.CreateScope();
                return await s.ServiceProvider.GetRequiredService<IInventoryUseCases>().PostStocktakeAsync(raceCancelId, adminId);
            });
            var cancelTask = Task.Run(async () =>
            {
                using var s = _factory.Services.CreateScope();
                return await s.ServiceProvider.GetRequiredService<IInventoryUseCases>().CancelStocktakeAsync(raceCancelId, adminId);
            });
            var postRes = await postTask;
            var cancelRes = await cancelTask;

            Assert.True((postRes.Outcome == InventoryOutcome.Succeeded) ^ (cancelRes.Outcome == InventoryOutcome.Succeeded));
            var loser = postRes.Outcome == InventoryOutcome.Succeeded ? cancelRes : postRes;
            Assert.Equal(InventoryOutcome.Conflict, loser.Outcome);
            Assert.Contains(loser.Errors!, e => e.Code == "StocktakeNotDraft");

            using (var verifyScope = _factory.Services.CreateScope())
            {
                var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var raceJes = await db.JournalEntries.AsNoTracking()
                    .Where(e => e.SourceDocumentId == raceCancelId)
                    .ToListAsync();
                tracker.JournalEntryIds.AddRange(raceJes.Select(j => j.Id));
                Assert.Equal(postRes.Outcome == InventoryOutcome.Succeeded ? 1 : 0, raceJes.Count);
            }
        }
        finally
        {
            await RestoreAndCleanupAsync(tracker);
        }
    }

    [Acc001SqlServerFact]
    public async Task ScenarioE_ZeroCostValidation_FlagOnAndFlagOffCompatibility()
    {
        var (adminId, warehouseId) = await VerifyBaselineAndResolveContextAsync();
        var tracker = new TestFixtureTracker { WarehouseId = warehouseId };
        _factory.Clock.SetUtcNow(DefaultClockUtc);

        try
        {
            await CaptureBaselineAsync(tracker);
            var (_, _, obOnVar) = await CreateTestProductAsync(tracker, "ZOBON");
            var (_, _, adjOnVar) = await CreateTestProductAsync(tracker, "ZADJON");
            var (_, _, stOnVar) = await CreateTestProductAsync(tracker, "ZSTON");
            var (_, _, stZeroVar) = await CreateTestProductAsync(tracker, "ZSTZV");
            var (_, _, obOffVar) = await CreateTestProductAsync(tracker, "ZOBOFF");
            var (_, _, adjOffVar) = await CreateTestProductAsync(tracker, "ZADJOFF");
            var (_, _, stOffVar) = await CreateTestProductAsync(tracker, "ZSTOFF");

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();

            // --- Flag ON ---
            await SetInventoryFlagAsync(db, true);

            // 1. Positive-qty Opening Balance with TotalValue = 0.00 is now valid under V1 zero-cost policy.
            _factory.Clock.SetUtcNow(new DateTimeOffset(2025, 12, 31, 10, 0, 0, TimeSpan.Zero));
            var obZero = await inventory.PostOpeningBalanceBatchAsync(
                new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(obOnVar, 5m, TotalValue: 0m)]), adminId);
            Assert.Equal(InventoryOutcome.Succeeded, obZero.Outcome);
            tracker.OpeningBalanceBatchIds.Add(obZero.Value);
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == obZero.Value));

            var obNeg = await inventory.PostOpeningBalanceBatchAsync(
                new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(obOnVar, 5m, TotalValue: -1m)]), adminId);
            Assert.Equal(InventoryOutcome.ValidationFailed, obNeg.Outcome);
            Assert.Contains(obNeg.Errors!, e => e.Code == "InvalidTotalValue");

            // 2. Manual Adjustment Increase with TotalValue = 0.00 is now valid and skips zero-total JE.
            _factory.Clock.SetUtcNow(DefaultClockUtc);
            var adjZero = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(adjOnVar, StockMovementDirection.Increase, 2m, $"Zero-{tracker.Tag}", TotalValue: 0m), adminId);
            Assert.Equal(InventoryOutcome.Succeeded, adjZero.Outcome);
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == adjZero.Value));

            var adjNeg = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(adjOnVar, StockMovementDirection.Increase, 2m, $"Neg-{tracker.Tag}", TotalValue: -1m), adminId);
            Assert.Equal(InventoryOutcome.ValidationFailed, adjNeg.Outcome);
            Assert.Contains(adjNeg.Errors!, e => e.Code == "InvalidTotalValue");

            // Positive value blends cleanly into zero-cost stock (2 @ 0.00 + 2 @ 100.00 => 4 @ 100.00, MWAC 25.00).
            var adjPos = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(adjOnVar, StockMovementDirection.Increase, 2m, $"Pos-{tracker.Tag}", TotalValue: 100m), adminId);
            Assert.Equal(InventoryOutcome.Succeeded, adjPos.Outcome);
            tracker.JournalEntryIds.Add((await GetSingleJeForSourceAsync(db, "ManualAdjustment", adjPos.Value)).Id);

            // 3. Zero-stock Stocktake Surplus with TotalValue = 0.00 is now valid and skips zero-total JE.
            var stOn = (await inventory.CreateStocktakeDraftAsync(
                new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [stOnVar]), adminId)).Value;
            tracker.StocktakeSessionIds.Add(stOn);
            var stNeg = await inventory.SaveStocktakeCountsAsync(
                new SaveStocktakeCountsInput(stOn, [new StocktakeCountLineInput(stOnVar, 2m, TotalValue: -5m)]));
            Assert.Equal(InventoryOutcome.ValidationFailed, stNeg.Outcome);
            Assert.Contains(stNeg.Errors!, e => e.Code == "InvalidTotalValue");

            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
                new SaveStocktakeCountsInput(stOn, [new StocktakeCountLineInput(stOnVar, 2m, TotalValue: 0m)]))).Outcome);
            var stZeroPost = await inventory.PostStocktakeAsync(stOn, adminId);
            Assert.Equal(InventoryOutcome.Succeeded, stZeroPost.Outcome);
            Assert.Empty(await db.JournalEntries.AsNoTracking().Where(e => e.SourceDocumentId == stOn).ToListAsync());

            // 4. Zero-variance Stocktake line (0 -> 0, null/0 TotalValue) remains valid!
            var stZeroVariance = (await inventory.CreateStocktakeDraftAsync(
                new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [stZeroVar]), adminId)).Value;
            tracker.StocktakeSessionIds.Add(stZeroVariance);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
                new SaveStocktakeCountsInput(stZeroVariance, [new StocktakeCountLineInput(stZeroVar, 0m, TotalValue: null)]))).Outcome);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.PostStocktakeAsync(stZeroVariance, adminId)).Outcome);
            Assert.Empty(await db.JournalEntries.AsNoTracking().Where(e => e.SourceDocumentId == stZeroVariance).ToListAsync());

            // Confirm zero 0.00 journal entries exist anywhere.
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.TotalDebit == 0m));

            // --- Flag OFF compatibility ---
            await SetInventoryFlagAsync(db, false);

            var obOff = await inventory.PostOpeningBalanceBatchAsync(
                new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(obOffVar, 4m, TotalValue: 0m)]), adminId);
            Assert.Equal(InventoryOutcome.Succeeded, obOff.Outcome);
            tracker.OpeningBalanceBatchIds.Add(obOff.Value);
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == obOff.Value));

            var adjOff = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(adjOffVar, StockMovementDirection.Increase, 3m, $"FlagOff-{tracker.Tag}", TotalValue: 0m), adminId);
            Assert.Equal(InventoryOutcome.Succeeded, adjOff.Outcome);
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == adjOff.Value));

            var stOff = (await inventory.CreateStocktakeDraftAsync(
                new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [stOffVar]), adminId)).Value;
            tracker.StocktakeSessionIds.Add(stOff);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
                new SaveStocktakeCountsInput(stOff, [new StocktakeCountLineInput(stOffVar, 2m, TotalValue: 0m)]))).Outcome);
            Assert.Equal(InventoryOutcome.Succeeded, (await inventory.PostStocktakeAsync(stOff, adminId)).Outcome);
            Assert.Empty(await db.JournalEntries.AsNoTracking().Where(e => e.SourceDocumentId == stOff).ToListAsync());
        }
        finally
        {
            _factory.Clock.SetUtcNow(DefaultClockUtc);
            await RestoreAndCleanupAsync(tracker);
        }
    }

    [Acc001SqlServerFact]
    public async Task ScenarioF_AtomicitySafetyClosedPeriodInactiveMappingDuplicateAndLegacyUncosted()
    {
        var (adminId, warehouseId) = await VerifyBaselineAndResolveContextAsync();
        var tracker = new TestFixtureTracker { WarehouseId = warehouseId };
        _factory.Clock.SetUtcNow(DefaultClockUtc);

        try
        {
            await CaptureBaselineAsync(tracker);
            var (catId, prodId, legacyVarId) = await CreateTestProductAsync(tracker, "LG");
            var (_, _, txVarId) = await CreateTestProductAsync(tracker, "TX");

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();
            var postingEngine = scope.ServiceProvider.GetRequiredService<IAccountingPostingEngine>();

            await SetInventoryFlagAsync(db, true);
            var beforeRecon = await GetInventoryReconAsync(accounting, Today);

            // 1. Synthetic legacy uncosted StockBalance (Quantity > 0, RemainingValue == 0) — does NOT touch the 12 baseline rows!
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO StockBalances (Id, WarehouseId, ProductId, ProductVariantId, QuantityOnHand, RemainingValue, UpdatedAtUtc)
                VALUES (@id, @wh, @p, @v, 5.000, 0.00, @ts);
                """,
                new SqlParameter("@id", Guid.NewGuid()),
                new SqlParameter("@wh", warehouseId),
                new SqlParameter("@p", prodId),
                new SqlParameter("@v", legacyVarId),
                new SqlParameter("@ts", DefaultClockUtc));

            var legacyDec = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(legacyVarId, StockMovementDirection.Decrease, 1m, $"LegacyDec-{tracker.Tag}"), adminId);
            Assert.Equal(InventoryOutcome.Succeeded, legacyDec.Outcome);
            var legacyBal = await db.StockBalances.AsNoTracking().SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == legacyVarId);
            Assert.Equal(4m, legacyBal.QuantityOnHand);
            Assert.Equal(0.00m, legacyBal.RemainingValue);
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == legacyDec.Value));

            // 2. Closed-period rollback: close 2026-12, verify full rollback (zero balance/movement/JE).
            var decPeriod = await db.AccountingPeriods.AsNoTracking()
                .SingleAsync(p => p.FiscalYear == 2026 && p.Month == 12);
            tracker.PeriodToRestore = new PeriodSnapshot
            {
                Id = decPeriod.Id,
                Status = (int)decPeriod.Status,
                ClosedAtUtc = decPeriod.ClosedAtUtc,
                ClosedByUserId = decPeriod.ClosedByUserId,
                ReopenedAtUtc = decPeriod.ReopenedAtUtc,
                ReopenedByUserId = decPeriod.ReopenedByUserId,
                LastReopenReason = decPeriod.LastReopenReason
            };
            var preAuditIds = await db.AccountingPeriodAuditLogs.AsNoTracking().Select(a => a.Id).ToListAsync();
            var closeRes = await accounting.ClosePeriodAsync(new ClosePeriodInput(decPeriod.Id), adminId);
            Assert.Equal(AccountingOutcome.Succeeded, closeRes.Outcome);
            tracker.PeriodAuditLogIds.AddRange(
                (await db.AccountingPeriodAuditLogs.AsNoTracking().Select(a => a.Id).ToListAsync()).Except(preAuditIds));

            var closedFail = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(txVarId, StockMovementDirection.Increase, 2m, $"Closed-{tracker.Tag}", TotalValue: 200m), adminId);
            Assert.Equal(InventoryOutcome.Conflict, closedFail.Outcome);
            Assert.Contains(closedFail.Errors!, e => e.Code == "PeriodClosed");
            Assert.False(await db.StockBalances.AsNoTracking().AnyAsync(b => b.ProductVariantId == txVarId));
            Assert.False(await db.StockMovements.AsNoTracking().AnyAsync(m => m.ProductVariantId == txVarId));

            // Reopen period via standalone SQL before next test.
            await RestorePeriodAsync(tracker.PeriodToRestore);
            tracker.PeriodToRestore = null;

            // 3. Inactive mapping rollback: point INVENTORY_SURPLUS to inactive 1150, verify full rollback.
            var surplusMapping = await db.AccountMappings.AsNoTracking()
                .SingleAsync(m => m.MappingKey == AccountingMappingKeys.InventorySurplus);
            var inactiveAccountId = await db.Accounts.AsNoTracking()
                .Where(a => a.Code == "1150" && !a.IsActive)
                .Select(a => a.Id)
                .SingleAsync();
            tracker.MappingToRestore = (surplusMapping.Id, surplusMapping.AccountId);
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE AccountMappings SET AccountId = @acc WHERE Id = @id;",
                new SqlParameter("@acc", inactiveAccountId),
                new SqlParameter("@id", surplusMapping.Id));

            var inactiveFail = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(txVarId, StockMovementDirection.Increase, 2m, $"InactiveMap-{tracker.Tag}", TotalValue: 200m), adminId);
            Assert.Equal(InventoryOutcome.Conflict, inactiveFail.Outcome);
            Assert.Contains(inactiveFail.Errors!, e => e.Code == "AccountInactiveOrNonPostable");
            Assert.False(await db.StockBalances.AsNoTracking().AnyAsync(b => b.ProductVariantId == txVarId));
            Assert.False(await db.StockMovements.AsNoTracking().AnyAsync(m => m.ProductVariantId == txVarId));

            await db.Database.ExecuteSqlRawAsync(
                "UPDATE AccountMappings SET AccountId = @acc WHERE Id = @id;",
                new SqlParameter("@acc", surplusMapping.AccountId),
                new SqlParameter("@id", surplusMapping.Id));
            tracker.MappingToRestore = null;

            // 4. Duplicate posting prevention on identical (SourceModule, SourceDocumentType, SourceDocumentId, PostingKey).
            var okAdj = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(txVarId, StockMovementDirection.Increase, 2m, $"DupBase-{tracker.Tag}", TotalValue: 200m), adminId);
            Assert.Equal(InventoryOutcome.Succeeded, okAdj.Outcome);
            var mov = await db.StockMovements.AsNoTracking().SingleAsync(m => m.Id == okAdj.Value);
            tracker.JournalEntryIds.Add((await GetSingleJeForSourceAsync(db, "ManualAdjustment", okAdj.Value)).Id);

            var dupReq = InventoryPostingBuilder.BuildManualAdjustmentRequest(mov, DefaultClockUtc, adminId)!;
            var dupPost = await postingEngine.PostAsync(dupReq);
            Assert.Equal(PostingOutcome.DuplicatePosting, dupPost.Outcome);
            Assert.Equal(1, await db.JournalEntries.AsNoTracking().CountAsync(e => e.SourceDocumentId == okAdj.Value));

            // 5. Incremental GL 1130 reconciliation variance == 0.00 (delta = +200.00).
            var afterRecon = await GetInventoryReconAsync(accounting, Today);
            Assert.Equal(200m, afterRecon.GlBalance - beforeRecon.GlBalance);
            Assert.Equal(200m, afterRecon.SubledgerBalance - beforeRecon.SubledgerBalance);
            Assert.Equal(0.00m, afterRecon.Variance - beforeRecon.Variance);
        }
        finally
        {
            await RestoreAndCleanupAsync(tracker);
        }
    }

    // --- Helpers ---

    private async Task<(string AdminId, Guid WarehouseId)> VerifyBaselineAndResolveContextAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admins = await userManager.GetUsersInRoleAsync("Admin");
        var adminId = admins.First(u => u.IsActive).Id;
        var warehouseId = await db.Warehouses.AsNoTracking()
            .Where(w => w.IsDefault && w.IsActive)
            .Select(w => w.Id)
            .SingleAsync();
        return (adminId, warehouseId);
    }

    private async Task CaptureBaselineAsync(TestFixtureTracker tracker)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        var settings = await db.AccountingSettings.AsNoTracking().SingleAsync(s => s.Id == AccountingSettings.SingletonId);
        tracker.OriginalPurchasingFlag = true;
        tracker.OriginalSalesFlag = true;
        tracker.OriginalInventoryFlag = true;
        tracker.OriginalCutoverDate = settings.CutoverDate;
        tracker.PreTestSequenceLastNumber = await db.JournalNumberSequences.AsNoTracking()
            .Where(s => s.FiscalYear == 2026)
            .Select(s => (int?)s.LastNumber)
            .SingleOrDefaultAsync();
    }

    private async Task<(Guid CatId, Guid ProdId, Guid VariantId)> CreateTestProductAsync(TestFixtureTracker tracker, string suffix)
    {
        using var scope = _factory.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
        var catId = (await catalog.CreateCategoryAsync($"S9Cat-{suffix}-{tracker.Tag}")).Value;
        tracker.CategoryIds.Add(catId);
        var baseUnitId = await ClothingStoreERP.IntegrationTests.Catalog.CatalogTestBaseUnit.EnsureActiveUnitIdAsync(catalog);
        var prodId = (await catalog.CreateProductAsync(new CreateProductInput(
            $"S9Prod-{suffix}-{tracker.Tag}", catId, null, null,
            [new CreateVariantInput($"S9-{suffix}-{tracker.Tag}", 150m, null, "M", "Black", BaseUnitId: baseUnitId)]))).Value;
        tracker.ProductIds.Add(prodId);
        var variantId = (await catalog.GetProductAsync(prodId)).Value!.Variants.Single().Id;
        tracker.VariantIds.Add(variantId);
        return (catId, prodId, variantId);
    }

    private static async Task SetInventoryFlagAsync(ApplicationDbContext db, bool value)
    {
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE AccountingSettings SET IsInventoryIntegrationActive = @val WHERE Id = 1;",
            new SqlParameter("@val", value));
    }

    private static async Task<JournalEntry> GetSingleJeForSourceAsync(ApplicationDbContext db, string docType, Guid sourceDocId)
    {
        return await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
            .SingleAsync(e => e.SourceModule == InventoryPostingKeys.SourceModule
                              && e.SourceDocumentType == docType
                              && e.SourceDocumentId == sourceDocId);
    }

    private static decimal GetLineAmount(JournalEntry entry, string accountCode, bool debit)
    {
        var line = entry.Lines.Single(l => l.AccountCodeSnapshot == accountCode);
        return debit ? line.Debit : line.Credit;
    }

    private static async Task<SubledgerReconciliationItemDto> GetInventoryReconAsync(IAccountingUseCases accounting, DateOnly asOfDate)
    {
        var res = await accounting.GetSubledgerReconciliationAsync(asOfDate);
        Assert.Equal(AccountingOutcome.Succeeded, res.Outcome);
        return res.Value!.Items.Single(i => i.MappingKey == AccountingMappingKeys.Inventory);
    }

    private static async Task RestorePeriodAsync(PeriodSnapshot snapshot)
    {
        var connStr = Acc001SqlServerFactAttribute.RequireApprovedConnectionString();
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync();
        await AssertDbNameAsync(conn);
        await ExecStandaloneAsync(conn,
            """
            UPDATE AccountingPeriods
            SET Status = @status, ClosedAtUtc = @cAt, ClosedByUserId = @cBy,
                ReopenedAtUtc = @rAt, ReopenedByUserId = @rBy, LastReopenReason = @rReason
            WHERE Id = @id;
            """,
            ("@id", snapshot.Id),
            ("@status", snapshot.Status),
            ("@cAt", (object?)snapshot.ClosedAtUtc ?? DBNull.Value),
            ("@cBy", (object?)snapshot.ClosedByUserId ?? DBNull.Value),
            ("@rAt", (object?)snapshot.ReopenedAtUtc ?? DBNull.Value),
            ("@rBy", (object?)snapshot.ReopenedByUserId ?? DBNull.Value),
            ("@rReason", (object?)snapshot.LastReopenReason ?? DBNull.Value));
    }

    private async Task RestoreAndCleanupAsync(TestFixtureTracker tracker)
    {
        var connStr = Acc001SqlServerFactAttribute.RequireApprovedConnectionString();
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync();
        await AssertDbNameAsync(conn);

        // 1. ALWAYS restore all 3 flags to false, mapping, and period snapshot OUTSIDE the delete tx.
        await ExecStandaloneAsync(conn,
            "UPDATE AccountingSettings SET IsPurchasingIntegrationActive = 0, IsSalesIntegrationActive = 0, IsInventoryIntegrationActive = 0 WHERE Id = 1;");

        if (tracker.MappingToRestore is { } m)
        {
            await ExecStandaloneAsync(conn,
                "UPDATE AccountMappings SET AccountId = @acc WHERE Id = @id;",
                ("@acc", m.OriginalAccountId), ("@id", m.MappingId));
        }

        if (tracker.PeriodToRestore is { } ps)
        {
            await ExecStandaloneAsync(conn,
                """
                UPDATE AccountingPeriods
                SET Status = @status, ClosedAtUtc = @cAt, ClosedByUserId = @cBy,
                    ReopenedAtUtc = @rAt, ReopenedByUserId = @rBy, LastReopenReason = @rReason
                WHERE Id = @id;
                """,
                ("@id", ps.Id),
                ("@status", ps.Status),
                ("@cAt", (object?)ps.ClosedAtUtc ?? DBNull.Value),
                ("@cBy", (object?)ps.ClosedByUserId ?? DBNull.Value),
                ("@rAt", (object?)ps.ReopenedAtUtc ?? DBNull.Value),
                ("@rBy", (object?)ps.ReopenedByUserId ?? DBNull.Value),
                ("@rReason", (object?)ps.LastReopenReason ?? DBNull.Value));
        }

        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync();
        try
        {
            if (tracker.PeriodAuditLogIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.PeriodAuditLogIds.Distinct().ToList(), out var names);
                await ExecAsync(conn, tx, $"DELETE FROM AccountingPeriodAuditLogs WHERE Id IN ({names});", p);
            }

            if (tracker.OpeningBalanceRecordIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.OpeningBalanceRecordIds.Distinct().ToList(), out var names);
                await ExecAsync(conn, tx, $"DELETE FROM OpeningBalanceRecords WHERE Id IN ({names});", p);
            }

            if (tracker.JournalEntryIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.JournalEntryIds.Distinct().ToList(), out var names);
                await ExecAsync(conn, tx, $"DELETE FROM JournalEntryLines WHERE JournalEntryId IN ({names});", p);
                await ExecAsync(conn, tx, $"DELETE FROM JournalEntries WHERE Id IN ({names});", p);
            }

            if (tracker.PreTestSequenceLastNumber.HasValue)
            {
                await ExecAsync(conn, tx,
                    """
                    DECLARE @maxRemaining int = ISNULL((
                        SELECT MAX(TRY_CAST(RIGHT(EntryNumber, 6) AS int))
                        FROM JournalEntries
                        WHERE FiscalYear = 2026 AND EntryNumber IS NOT NULL
                    ), 0);
                    IF @maxRemaining <= @origLast
                        UPDATE JournalNumberSequences SET LastNumber = @origLast WHERE FiscalYear = 2026;
                    """,
                    ("@origLast", tracker.PreTestSequenceLastNumber.Value));
            }

            if (tracker.StocktakeSessionIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.StocktakeSessionIds.Distinct().ToList(), out var names);
                await ExecAsync(conn, tx, $"DELETE FROM StocktakeLines WHERE StocktakeSessionId IN ({names});", p);
            }

            if (tracker.VariantIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.VariantIds.Distinct().ToList(), out var names);
                await ExecAsync(conn, tx, $"DELETE FROM StockMovements WHERE ProductVariantId IN ({names});", p);
                await ExecAsync(conn, tx, $"DELETE FROM StockBalances WHERE ProductVariantId IN ({names});", p);
            }

            if (tracker.StocktakeSessionIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.StocktakeSessionIds.Distinct().ToList(), out var names);
                await ExecAsync(conn, tx, $"DELETE FROM StocktakeSessions WHERE Id IN ({names});", p);
            }

            if (tracker.OpeningBalanceBatchIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.OpeningBalanceBatchIds.Distinct().ToList(), out var names);
                await ExecAsync(conn, tx, $"DELETE FROM OpeningBalanceBatches WHERE Id IN ({names});", p);
            }

            if (tracker.VariantIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.VariantIds.Distinct().ToList(), out var names);
                await ExecAsync(conn, tx, $"DELETE FROM ProductVariants WHERE Id IN ({names});", p);
            }

            if (tracker.ProductIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.ProductIds.Distinct().ToList(), out var names);
                await ExecAsync(conn, tx, $"DELETE FROM Products WHERE Id IN ({names});", p);
            }

            if (tracker.CategoryIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.CategoryIds.Distinct().ToList(), out var names);
                await ExecAsync(conn, tx, $"DELETE FROM Categories WHERE Id IN ({names});", p);
            }

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private static async Task AssertDbNameAsync(SqlConnection conn)
    {
        await using var guard = conn.CreateCommand();
        guard.CommandText = "SELECT DB_NAME();";
        var dbName = (string?)await guard.ExecuteScalarAsync();
        if (!string.Equals(dbName, Acc001SqlServerFactAttribute.DedicatedDatabaseName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"ABORT: expected '{Acc001SqlServerFactAttribute.DedicatedDatabaseName}', got '{dbName}'.");
        }
    }

    private static async Task ExecStandaloneAsync(SqlConnection conn, string sql, params (string Name, object Value)[] parameters)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.Add(new SqlParameter(name, value));
        }

        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task ExecAsync(SqlConnection conn, SqlTransaction tx, string sql, params (string Name, object Value)[] parameters)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.Add(new SqlParameter(name, value));
        }

        await cmd.ExecuteNonQueryAsync();
    }

    private static (string Name, object Value)[] BuildGuidInParams(IReadOnlyList<Guid> ids, out string names)
    {
        var arr = new (string, object)[ids.Count];
        var nameList = new string[ids.Count];
        for (var i = 0; i < ids.Count; i++)
        {
            var n = $"@p{i}";
            nameList[i] = n;
            arr[i] = (n, ids[i]);
        }

        names = string.Join(", ", nameList);
        return arr;
    }
}
