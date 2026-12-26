using System.Reflection;
using ClothingStoreERP.Domain.Inventory;

namespace ClothingStoreERP.UnitTests.Inventory;

public sealed class InventoryDomainTests
{
    private static readonly DateTimeOffset BaseTimestamp =
        new(2026, 12, 20, 10, 30, 0, TimeSpan.Zero);

    private const string ActingUserId = "user-admin-001";

    [Fact]
    public void InventoryEnumsExposeApprovedRelease1ValuesOnly()
    {
        Assert.Equal(
            [
                StockMovementType.OpeningBalance,
                StockMovementType.ManualAdjustment,
                StockMovementType.PurchaseReceipt,
                StockMovementType.PurchaseReturn,
                StockMovementType.SalesIssue,
                StockMovementType.SalesReturn,
                StockMovementType.TransferOut,
                StockMovementType.TransferIn
            ],
            Enum.GetValues<StockMovementType>());
        Assert.Equal([StockMovementDirection.Increase, StockMovementDirection.Decrease], Enum.GetValues<StockMovementDirection>());
        Assert.Equal(
            [
                StockMovementSource.OpeningBalance,
                StockMovementSource.ManualAdjustment,
                StockMovementSource.Stocktake,
                StockMovementSource.PurchaseInvoice,
                StockMovementSource.PurchaseReturn,
                StockMovementSource.SalesInvoice,
                StockMovementSource.SalesReturn,
                StockMovementSource.StockTransfer
            ],
            Enum.GetValues<StockMovementSource>());
        Assert.Equal([StocktakeStatus.Draft, StocktakeStatus.Posted, StocktakeStatus.Cancelled], Enum.GetValues<StocktakeStatus>());
        Assert.Equal([StockTransferStatus.Draft, StockTransferStatus.Posted, StockTransferStatus.Cancelled], Enum.GetValues<StockTransferStatus>());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("1.5")]
    [InlineData("12.345")]
    [InlineData("999999999999999.999")]
    public void QuantityValidationAcceptsValidDecimal18Scale3NonNegativeValues(string raw)
    {
        var value = decimal.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);

        Assert.True(QuantityValidation.HasValidScale(value));
        QuantityValidation.EnsureNonNegative(value, "quantity");
    }

    [Theory]
    [InlineData("-0.001")]
    [InlineData("-10")]
    [InlineData("1.2345")]
    [InlineData("1000000000000000")]
    public void QuantityValidationRejectsInvalidNonNegativeValues(string raw)
    {
        var value = decimal.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);

        Assert.ThrowsAny<ArgumentException>(() => QuantityValidation.EnsureNonNegative(value, "quantity"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("0.0001")]
    [InlineData("1000000000000000")]
    public void QuantityValidationEnsurePositiveRejectsZeroNegativeScaleAndOverflow(string raw)
    {
        var value = decimal.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);

        Assert.ThrowsAny<ArgumentException>(() => QuantityValidation.EnsurePositive(value, "quantity"));
    }

    [Fact]
    public void WarehouseCreateTrimsValidatesAndComputesNormalizedCodeKey()
    {
        var warehouse = Warehouse.Create("  main-01  ", "  Main Warehouse  ", isDefault: true, isActive: true);

        Assert.NotEqual(Guid.Empty, warehouse.Id);
        Assert.Equal("main-01", warehouse.Code);
        Assert.Equal("Main Warehouse", warehouse.Name);
        Assert.Equal("MAIN-01", warehouse.GetCodeComparisonKey());
        Assert.True(warehouse.IsDefault);
        Assert.True(warehouse.IsActive);

        Assert.Throws<ArgumentException>(() => Warehouse.Create("   ", "Main"));
        Assert.Throws<ArgumentException>(() => Warehouse.Create("MAIN", "   "));
        Assert.Throws<ArgumentException>(() => Warehouse.Create(new string('A', Warehouse.CodeMaxLength + 1), "Main"));
        Assert.Throws<ArgumentException>(() => Warehouse.Create("MAIN", new string('B', Warehouse.NameMaxLength + 1)));
        Assert.Throws<ArgumentException>(() => Warehouse.Create("MAIN", "Main", isDefault: true, isActive: false));
        Assert.Throws<ArgumentException>(() => Warehouse.Create("MAIN", "Main", responsibleUserId: new string('U', Warehouse.UserIdMaxLength + 1)));
    }

    [Fact]
    public void WarehouseSupportsOptionalResponsibleUserUpdatesActivationAndDefaultTransitions()
    {
        var warehouse = Warehouse.Create("  wh-2  ", "  Secondary  ", isDefault: false, isActive: true, responsibleUserId: "  user-1  ");
        Assert.Equal("user-1", warehouse.ResponsibleUserId);

        warehouse.UpdateDetails("  WH-02  ", "  مخزن فرعي  ", "   ");
        Assert.Equal("WH-02", warehouse.Code);
        Assert.Equal("مخزن فرعي", warehouse.Name);
        Assert.Null(warehouse.ResponsibleUserId);

        warehouse.SetActive(false);
        Assert.False(warehouse.IsActive);
        Assert.Throws<InvalidOperationException>(() => warehouse.MarkAsDefault());

        warehouse.SetActive(true);
        warehouse.MarkAsDefault();
        Assert.True(warehouse.IsDefault);
        Assert.Throws<InvalidOperationException>(() => warehouse.SetActive(false));

        warehouse.ClearDefault();
        Assert.False(warehouse.IsDefault);
        warehouse.SetActive(false);
        Assert.False(warehouse.IsActive);
    }

    [Fact]
    public void StockTransferValidatesWarehousesLinesAndLifecycleTransitions()
    {
        var fromWh = Guid.NewGuid();
        var toWh = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var line = StockTransferLine.Create(productId, variantId, "SKU-TRF", 5m, "Move");

        Assert.Throws<ArgumentException>(() => StockTransfer.CreateDraft(
            fromWh, fromWh, new DateOnly(2026, 12, 26), null, BaseTimestamp, "admin-1", [line]));

        var transfer = StockTransfer.CreateDraft(
            fromWh, toWh, new DateOnly(2026, 12, 26), "Restock branch", BaseTimestamp, "admin-1", [line]);

        Assert.Equal(StockTransferStatus.Draft, transfer.Status);
        Assert.StartsWith("TRF-", transfer.TransferNumber);
        Assert.Single(transfer.Lines);

        var outMovement = StockMovement.CreateTransferOut(
            fromWh, productId, variantId, "SKU-TRF", 5m, 10m, transfer.Id, BaseTimestamp, "admin-1");
        var inMovement = StockMovement.CreateTransferIn(
            toWh, productId, variantId, "SKU-TRF", 5m, 5m, transfer.Id, BaseTimestamp, "admin-1");
        Assert.Equal(StockMovementType.TransferOut, outMovement.MovementType);
        Assert.Equal(StockMovementDirection.Decrease, outMovement.Direction);
        Assert.Equal(StockMovementType.TransferIn, inMovement.MovementType);
        Assert.Equal(StockMovementDirection.Increase, inMovement.Direction);
        Assert.Equal(transfer.Id, outMovement.StockTransferId);
        Assert.Equal(transfer.Id, inMovement.StockTransferId);

        transfer.Post(BaseTimestamp.AddMinutes(5), "admin-1");
        Assert.Equal(StockTransferStatus.Posted, transfer.Status);
        Assert.Throws<InvalidOperationException>(() => transfer.Cancel(BaseTimestamp.AddMinutes(6), "admin-1"));
    }

    [Fact]
    public void StockBalanceCreateValidatesIdentifiersAndInitialQuantity()
    {
        var warehouseId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();

        var balance = StockBalance.Create(warehouseId, productId, variantId, BaseTimestamp, 12.375m);

        Assert.NotEqual(Guid.Empty, balance.Id);
        Assert.Equal(warehouseId, balance.WarehouseId);
        Assert.Equal(productId, balance.ProductId);
        Assert.Equal(variantId, balance.ProductVariantId);
        Assert.Equal(12.375m, balance.QuantityOnHand);
        Assert.Equal(BaseTimestamp, balance.UpdatedAtUtc);

        Assert.Throws<ArgumentException>(() => StockBalance.Create(Guid.Empty, productId, variantId, BaseTimestamp));
        Assert.Throws<ArgumentException>(() => StockBalance.Create(warehouseId, Guid.Empty, variantId, BaseTimestamp));
        Assert.Throws<ArgumentException>(() => StockBalance.Create(warehouseId, productId, Guid.Empty, BaseTimestamp));
        Assert.Throws<ArgumentOutOfRangeException>(() => StockBalance.Create(warehouseId, productId, variantId, BaseTimestamp, -0.001m));
        Assert.Throws<ArgumentException>(() => StockBalance.Create(warehouseId, productId, variantId, BaseTimestamp, 1.1234m));
    }

    [Fact]
    public void StockBalanceApplyMovementSupportsFractionalDeltasAndRejectsNegativeStock()
    {
        var balance = StockBalance.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseTimestamp, 1.500m);
        var t1 = BaseTimestamp.AddMinutes(5);
        var t2 = BaseTimestamp.AddMinutes(10);
        var t3 = BaseTimestamp.AddMinutes(15);

        var afterIncrease = balance.ApplyMovement(StockMovementDirection.Increase, 2.255m, t1);
        Assert.Equal(3.755m, afterIncrease);
        Assert.Equal(3.755m, balance.QuantityOnHand);
        Assert.Equal(t1, balance.UpdatedAtUtc);

        var afterDecrease = balance.ApplyMovement(StockMovementDirection.Decrease, 1.255m, t2);
        Assert.Equal(2.500m, afterDecrease);
        Assert.Equal(2.500m, balance.QuantityOnHand);
        Assert.Equal(t2, balance.UpdatedAtUtc);

        var insufficient = Assert.Throws<InsufficientStockException>(
            () => balance.ApplyMovement(StockMovementDirection.Decrease, 2.501m, t3));

        Assert.Equal(2.501m, insufficient.RequestedQuantity);
        Assert.Equal(2.500m, insufficient.AvailableQuantity);
        Assert.Contains("2.500", insufficient.Message, StringComparison.Ordinal);
        Assert.Equal(2.500m, balance.QuantityOnHand);
        Assert.Equal(t2, balance.UpdatedAtUtc);

        Assert.Throws<ArgumentOutOfRangeException>(() => balance.ApplyMovement(StockMovementDirection.Increase, 0m, t3));
        Assert.Throws<ArgumentOutOfRangeException>(() => balance.ApplyMovement(StockMovementDirection.Decrease, -1m, t3));
        Assert.Throws<ArgumentException>(() => balance.ApplyMovement(StockMovementDirection.Increase, 0.1234m, t3));
        Assert.Throws<ArgumentOutOfRangeException>(() => balance.ApplyMovement((StockMovementDirection)99, 1m, t3));
    }

    [Fact]
    public void StockBalanceApplyMovementRejectsDecimal18Scale3Overflow()
    {
        var balance = StockBalance.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            BaseTimestamp,
            QuantityValidation.MaxValue);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => balance.ApplyMovement(StockMovementDirection.Increase, 0.001m, BaseTimestamp.AddMinutes(1)));
        Assert.Equal(QuantityValidation.MaxValue, balance.QuantityOnHand);
    }

    [Fact]
    public void StockMovementFactoriesPopulateFieldsAndAreImmutable()
    {
        var warehouseId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var batchId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        var opening = StockMovement.CreateOpeningBalance(
            warehouseId,
            productId,
            variantId,
            "  SKU-RED-M  ",
            10.500m,
            10.500m,
            batchId,
            BaseTimestamp,
            ActingUserId,
            notes: "   ");

        Assert.Equal(StockMovementType.OpeningBalance, opening.MovementType);
        Assert.Equal(StockMovementDirection.Increase, opening.Direction);
        Assert.Equal(StockMovementSource.OpeningBalance, opening.SourceType);
        Assert.Equal("SKU-RED-M", opening.SkuSnapshot);
        Assert.Equal(10.500m, opening.Quantity);
        Assert.Equal(10.500m, opening.BalanceAfter);
        Assert.Equal(10.500m, opening.SignedQuantityDelta);
        Assert.Equal(StockMovement.DefaultOpeningBalanceReason, opening.Reason);
        Assert.Null(opening.Notes);
        Assert.Equal(batchId, opening.OpeningBalanceBatchId);
        Assert.Null(opening.StocktakeSessionId);
        Assert.Equal(BaseTimestamp, opening.OccurredAtUtc);
        Assert.Equal(ActingUserId, opening.PerformedByUserId);

        var adjustment = StockMovement.CreateManualAdjustment(
            warehouseId,
            productId,
            variantId,
            "SKU-RED-M",
            StockMovementDirection.Decrease,
            2.250m,
            8.250m,
            "  Damaged item  ",
            BaseTimestamp,
            ActingUserId,
            "  Torn seam  ");

        Assert.Equal(StockMovementType.ManualAdjustment, adjustment.MovementType);
        Assert.Equal(StockMovementSource.ManualAdjustment, adjustment.SourceType);
        Assert.Equal(-2.250m, adjustment.SignedQuantityDelta);
        Assert.Equal("Damaged item", adjustment.Reason);
        Assert.Equal("Torn seam", adjustment.Notes);
        Assert.Null(adjustment.OpeningBalanceBatchId);
        Assert.Null(adjustment.StocktakeSessionId);

        var stocktake = StockMovement.CreateStocktakeVariance(
            warehouseId,
            productId,
            variantId,
            "SKU-RED-M",
            StockMovementDirection.Decrease,
            0.250m,
            8.000m,
            sessionId,
            BaseTimestamp,
            ActingUserId);

        Assert.Equal(StockMovementType.ManualAdjustment, stocktake.MovementType);
        Assert.Equal(StockMovementSource.Stocktake, stocktake.SourceType);
        Assert.Equal(sessionId, stocktake.StocktakeSessionId);
        Assert.Null(stocktake.OpeningBalanceBatchId);
        Assert.Equal(StockMovement.DefaultStocktakeVarianceReason, stocktake.Reason);
        Assert.Equal(-0.250m, stocktake.SignedQuantityDelta);

        // Verify immutability surface: no public setters or mutating methods.
        var publicSetters = typeof(StockMovement)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.SetMethod is { IsPublic: true });
        Assert.Empty(publicSetters);

        var publicInstanceMethods = typeof(StockMovement)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName);
        Assert.Empty(publicInstanceMethods);
    }

    [Fact]
    public void StockMovementFactoriesRejectInvalidInputs()
    {
        var warehouseId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => StockMovement.CreateManualAdjustment(
            warehouseId, productId, variantId, "SKU-1", StockMovementDirection.Increase, 1m, 1m, "   ", BaseTimestamp, ActingUserId));
        Assert.Throws<ArgumentException>(() => StockMovement.CreateManualAdjustment(
            warehouseId, productId, variantId, "   ", StockMovementDirection.Increase, 1m, 1m, "Found", BaseTimestamp, ActingUserId));
        Assert.Throws<ArgumentException>(() => StockMovement.CreateManualAdjustment(
            warehouseId, productId, variantId, "SKU-1", StockMovementDirection.Increase, 1m, 1m, "Found", BaseTimestamp, "   "));
        Assert.Throws<ArgumentOutOfRangeException>(() => StockMovement.CreateManualAdjustment(
            warehouseId, productId, variantId, "SKU-1", StockMovementDirection.Increase, 0m, 0m, "Found", BaseTimestamp, ActingUserId));
        Assert.Throws<ArgumentOutOfRangeException>(() => StockMovement.CreateManualAdjustment(
            warehouseId, productId, variantId, "SKU-1", StockMovementDirection.Increase, 1m, -0.001m, "Found", BaseTimestamp, ActingUserId));
        Assert.Throws<ArgumentException>(() => StockMovement.CreateManualAdjustment(
            warehouseId, productId, variantId, "SKU-1", StockMovementDirection.Increase, 1.1234m, 1m, "Found", BaseTimestamp, ActingUserId));
        Assert.Throws<ArgumentException>(() => StockMovement.CreateOpeningBalance(
            warehouseId, productId, variantId, "SKU-1", 1m, 1m, Guid.Empty, BaseTimestamp, ActingUserId));
        Assert.Throws<ArgumentException>(() => StockMovement.CreateStocktakeVariance(
            warehouseId, productId, variantId, "SKU-1", StockMovementDirection.Increase, 1m, 1m, Guid.Empty, BaseTimestamp, ActingUserId));
        Assert.Throws<ArgumentException>(() => StockMovement.CreateManualAdjustment(
            warehouseId, productId, variantId, "SKU-1", StockMovementDirection.Increase, 1m, 1m,
            new string('R', StockMovement.ReasonMaxLength + 1), BaseTimestamp, ActingUserId));
        Assert.Throws<ArgumentException>(() => StockMovement.CreateManualAdjustment(
            warehouseId, productId, variantId, "SKU-1", StockMovementDirection.Increase, 1m, 1m,
            "Valid reason", BaseTimestamp, ActingUserId, new string('N', StockMovement.NotesMaxLength + 1)));
    }

    [Fact]
    public void OpeningBalanceBatchCreateValidatesMultiSkuConsistency()
    {
        var batchId = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantA = Guid.NewGuid();
        var variantB = Guid.NewGuid();

        var movementA = StockMovement.CreateOpeningBalance(
            warehouseId, productId, variantA, "SKU-A", 5.5m, 5.5m, batchId, BaseTimestamp, ActingUserId);
        var movementB = StockMovement.CreateOpeningBalance(
            warehouseId, productId, variantB, "SKU-B", 2.250m, 2.250m, batchId, BaseTimestamp, ActingUserId);

        var batch = OpeningBalanceBatch.Create(
            batchId, warehouseId, "  OB-20261220-001  ", BaseTimestamp, ActingUserId, [movementA, movementB], "  Initial load  ");

        Assert.Equal(batchId, batch.Id);
        Assert.Equal("OB-20261220-001", batch.BatchNumber);
        Assert.Equal("Initial load", batch.Notes);
        Assert.Equal(2, batch.Movements.Count);

        // Empty batch rejected.
        Assert.Throws<ArgumentException>(() =>
            OpeningBalanceBatch.Create(Guid.NewGuid(), warehouseId, "OB-EMPTY", BaseTimestamp, ActingUserId, []));

        // Duplicate variant rejected.
        var duplicateBatchId = Guid.NewGuid();
        var dup1 = StockMovement.CreateOpeningBalance(
            warehouseId, productId, variantA, "SKU-A", 1m, 1m, duplicateBatchId, BaseTimestamp, ActingUserId);
        var dup2 = StockMovement.CreateOpeningBalance(
            warehouseId, productId, variantA, "SKU-A", 2m, 3m, duplicateBatchId, BaseTimestamp, ActingUserId);
        Assert.Throws<InvalidOperationException>(() =>
            OpeningBalanceBatch.Create(duplicateBatchId, warehouseId, "OB-DUP", BaseTimestamp, ActingUserId, [dup1, dup2]));

        // Non-OpeningBalance movement rejected.
        var wrongType = StockMovement.CreateManualAdjustment(
            warehouseId, productId, variantA, "SKU-A", StockMovementDirection.Increase, 1m, 1m, "Found", BaseTimestamp, ActingUserId);
        Assert.Throws<InvalidOperationException>(() =>
            OpeningBalanceBatch.Create(Guid.NewGuid(), warehouseId, "OB-WRONG", BaseTimestamp, ActingUserId, [wrongType]));

        // Mismatched batch ID / timestamp / user rejected.
        var otherBatchId = Guid.NewGuid();
        var mismatchedBatch = StockMovement.CreateOpeningBalance(
            warehouseId, productId, variantA, "SKU-A", 1m, 1m, Guid.NewGuid(), BaseTimestamp, ActingUserId);
        Assert.Throws<InvalidOperationException>(() =>
            OpeningBalanceBatch.Create(otherBatchId, warehouseId, "OB-MISMATCH", BaseTimestamp, ActingUserId, [mismatchedBatch]));

        var mismatchedTime = StockMovement.CreateOpeningBalance(
            warehouseId, productId, variantA, "SKU-A", 1m, 1m, otherBatchId, BaseTimestamp.AddSeconds(1), ActingUserId);
        Assert.Throws<InvalidOperationException>(() =>
            OpeningBalanceBatch.Create(otherBatchId, warehouseId, "OB-TIME", BaseTimestamp, ActingUserId, [mismatchedTime]));

        var mismatchedUser = StockMovement.CreateOpeningBalance(
            warehouseId, productId, variantA, "SKU-A", 1m, 1m, otherBatchId, BaseTimestamp, "other-user");
        Assert.Throws<InvalidOperationException>(() =>
            OpeningBalanceBatch.Create(otherBatchId, warehouseId, "OB-USER", BaseTimestamp, ActingUserId, [mismatchedUser]));
    }

    [Fact]
    public void StocktakeSessionEnforcesDraftCountRefreshPostAndTerminalStateRules()
    {
        var sessionId = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantSurplus = Guid.NewGuid();
        var variantMatch = Guid.NewGuid();
        var variantShortage = Guid.NewGuid();

        var line1 = StocktakeLine.Create(sessionId, productId, variantSurplus, systemQuantitySnapshot: 5.000m);
        var line2 = StocktakeLine.Create(sessionId, productId, variantMatch, systemQuantitySnapshot: 3.250m);
        var line3 = StocktakeLine.Create(sessionId, productId, variantShortage, systemQuantitySnapshot: 8.000m);

        Assert.Null(line1.PhysicalQuantity);
        Assert.Null(line1.VarianceQuantity);

        var session = StocktakeSession.CreateDraft(
            sessionId, warehouseId, "  ST-20261220-001  ", BaseTimestamp, ActingUserId, [line1, line2, line3], "  Weekly count  ");

        Assert.Equal(StocktakeStatus.Draft, session.Status);
        Assert.Equal("ST-20261220-001", session.ReferenceNumber);
        Assert.Equal("Weekly count", session.Notes);

        // Cannot post while lines are uncounted.
        Assert.Throws<InvalidOperationException>(() => session.EnsureReadyToPost());

        // Record counts including fractional variance.
        session.RecordLineCount(variantSurplus, 5.000m, 6.125m, "Found extra");
        session.RecordLineCount(variantMatch, 3.250m, 3.250m);
        session.RecordLineCount(variantShortage, 8.000m, 7.500m, "Missing 0.5");

        Assert.Equal(1.125m, line1.VarianceQuantity);
        Assert.Equal(0m, line2.VarianceQuantity);
        Assert.Equal(-0.500m, line3.VarianceQuantity);

        // RefreshSystemSnapshots validates atomically (no partial update if a key is missing).
        Assert.Throws<InvalidOperationException>(() => session.RefreshSystemSnapshots(
            new Dictionary<Guid, decimal>
            {
                [variantSurplus] = 9.000m,
                [variantMatch] = 3.250m
            }));
        Assert.Equal(5.000m, line1.SystemQuantitySnapshot);

        var movementSurplusId = Guid.NewGuid();
        var movementShortageId = Guid.NewGuid();

        // Rejects movement linked to zero-variance line.
        Assert.Throws<InvalidOperationException>(() => session.Post(
            BaseTimestamp.AddHours(1),
            ActingUserId,
            new Dictionary<Guid, Guid>
            {
                [variantSurplus] = movementSurplusId,
                [variantMatch] = Guid.NewGuid(),
                [variantShortage] = movementShortageId
            }));
        Assert.Equal(StocktakeStatus.Draft, session.Status);

        // Rejects missing movement for non-zero variance line.
        Assert.Throws<InvalidOperationException>(() => session.Post(
            BaseTimestamp.AddHours(1),
            ActingUserId,
            new Dictionary<Guid, Guid>
            {
                [variantSurplus] = movementSurplusId
            }));
        Assert.Equal(StocktakeStatus.Draft, session.Status);

        // Valid posting links only non-zero variance movements and retains zero-variance line.
        var postedAt = BaseTimestamp.AddHours(1);
        session.Post(
            postedAt,
            ActingUserId,
            new Dictionary<Guid, Guid>
            {
                [variantSurplus] = movementSurplusId,
                [variantShortage] = movementShortageId
            });

        Assert.Equal(StocktakeStatus.Posted, session.Status);
        Assert.Equal(postedAt, session.PostedAtUtc);
        Assert.Equal(ActingUserId, session.PostedByUserId);
        Assert.Equal(movementSurplusId, line1.AdjustmentMovementId);
        Assert.Null(line2.AdjustmentMovementId);
        Assert.Equal(movementShortageId, line3.AdjustmentMovementId);

        // Terminal Posted state rejects further mutations/posting/cancelling.
        Assert.Throws<InvalidOperationException>(() => session.RecordLineCount(variantMatch, 3.250m, 4m));
        Assert.Throws<InvalidOperationException>(() => session.RefreshSystemSnapshots(
            new Dictionary<Guid, decimal>
            {
                [variantSurplus] = 6.125m,
                [variantMatch] = 3.250m,
                [variantShortage] = 7.500m
            }));
        Assert.Throws<InvalidOperationException>(() => session.Cancel(postedAt.AddMinutes(5), ActingUserId));
        Assert.Throws<InvalidOperationException>(() => session.Post(postedAt.AddMinutes(5), ActingUserId, new Dictionary<Guid, Guid>()));
    }

    [Fact]
    public void StocktakeSessionCancelAndDraftGuardsWorkAsExpected()
    {
        var sessionId = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();

        // Empty lines and duplicate lines rejected.
        Assert.Throws<ArgumentException>(() =>
            StocktakeSession.CreateDraft(sessionId, warehouseId, "ST-EMPTY", BaseTimestamp, ActingUserId, []));

        var dup1 = StocktakeLine.Create(sessionId, productId, variantId, 1m);
        var dup2 = StocktakeLine.Create(sessionId, productId, variantId, 1m);
        Assert.Throws<InvalidOperationException>(() =>
            StocktakeSession.CreateDraft(sessionId, warehouseId, "ST-DUP", BaseTimestamp, ActingUserId, [dup1, dup2]));

        // Mismatched session ID rejected.
        var foreignLine = StocktakeLine.Create(Guid.NewGuid(), productId, variantId, 1m);
        Assert.Throws<InvalidOperationException>(() =>
            StocktakeSession.CreateDraft(sessionId, warehouseId, "ST-FOREIGN", BaseTimestamp, ActingUserId, [foreignLine]));

        // Valid cancel transitions Draft -> Cancelled and locks terminal state.
        var validSession = StocktakeSession.CreateDraft(sessionId, warehouseId, "ST-CANCEL", BaseTimestamp, ActingUserId, [dup1]);
        var cancelledAt = BaseTimestamp.AddMinutes(30);
        validSession.Cancel(cancelledAt, ActingUserId);

        Assert.Equal(StocktakeStatus.Cancelled, validSession.Status);
        Assert.Equal(cancelledAt, validSession.CancelledAtUtc);
        Assert.Equal(ActingUserId, validSession.CancelledByUserId);
        Assert.Throws<InvalidOperationException>(() => validSession.RecordLineCount(variantId, 1m, 1m));
        Assert.Throws<InvalidOperationException>(() => validSession.Cancel(cancelledAt.AddMinutes(1), ActingUserId));
    }
}
