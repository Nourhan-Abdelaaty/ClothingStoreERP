using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using Xunit;

namespace ClothingStoreERP.UnitTests.Inventory;

public sealed class InventoryPostingBuilderTests
{
    private static readonly Guid WarehouseId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProductId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid VariantA = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid VariantB = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset Timestamp = new(2026, 5, 10, 14, 30, 0, TimeSpan.Zero);
    private const string ActorUserId = "admin-user-1";

    [Fact]
    public void PostingKeys_AreUniqueAndWithinSafeReversalLength()
    {
        var keys = new[]
        {
            InventoryPostingKeys.OpeningBalancePost,
            InventoryPostingKeys.ManualAdjustment,
            InventoryPostingKeys.StocktakeSurplus,
            InventoryPostingKeys.StocktakeShortage
        };

        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
        foreach (var key in keys)
        {
            Assert.False(string.IsNullOrWhiteSpace(key));
            Assert.True(key.Length + ":Reversal".Length <= JournalEntry.PostingKeyMaxLength, $"Key '{key}' exceeds safe length.");
        }
    }

    [Fact]
    public void BuildOpeningBalanceBatchRequest_SumsBatchTotal_AndUsesInventoryAndOpeningBalanceEquity()
    {
        var batchId = Guid.NewGuid();
        var m1 = StockMovement.CreateOpeningBalance(
            WarehouseId, ProductId, VariantA, "SKU-A", 10m, 10m, batchId, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(10m, 100m, 1000.00m, 1000.00m));
        var m2 = StockMovement.CreateOpeningBalance(
            WarehouseId, ProductId, VariantB, "SKU-B", 5m, 5m, batchId, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(5m, 50m, 250.55m, 250.55m));
        var batch = OpeningBalanceBatch.Create(batchId, WarehouseId, "OB-20260510-ABCD1234", Timestamp, ActorUserId, [m1, m2], "Initial stock");

        var request = InventoryPostingBuilder.BuildOpeningBalanceBatchRequest(batch, Timestamp, ActorUserId);

        Assert.NotNull(request);
        Assert.Equal(DateOnly.FromDateTime(Timestamp.UtcDateTime), request.EntryDate);
        Assert.Equal(JournalEntryType.OpeningBalance, request.EntryType);
        Assert.Equal(InventoryPostingKeys.SourceModule, request.SourceModule);
        Assert.Equal(InventoryPostingKeys.OpeningBalanceBatchDocType, request.SourceDocumentType);
        Assert.Equal(batch.Id, request.SourceDocumentId);
        Assert.Equal(batch.BatchNumber, request.SourceDocumentNumber);
        Assert.Equal(InventoryPostingKeys.OpeningBalancePost, request.PostingKey);
        Assert.Equal("Initial stock", request.Notes);
        Assert.Equal(2, request.Lines.Count);
        AssertBalancedMappingOnly(request, 1250.55m);
        AssertLine(request, AccountingMappingKeys.Inventory, 1250.55m, 0m);
        AssertLine(request, AccountingMappingKeys.OpeningBalanceEquity, 0m, 1250.55m);
    }

    [Fact]
    public void BuildOpeningBalanceBatchRequest_ReturnsNull_WhenTotalIsZero()
    {
        var batchId = Guid.NewGuid();
        var m1 = StockMovement.CreateOpeningBalance(
            WarehouseId, ProductId, VariantA, "SKU-A", 10m, 10m, batchId, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(10m, 0m, 0m, 0m));
        var batch = OpeningBalanceBatch.Create(batchId, WarehouseId, "OB-20260510-ZERO0001", Timestamp, ActorUserId, [m1]);

        var request = InventoryPostingBuilder.BuildOpeningBalanceBatchRequest(batch, Timestamp, ActorUserId);

        Assert.Null(request);
    }

    [Fact]
    public void BuildOpeningBalanceBatchRequest_Throws_WhenMovementCostMissing()
    {
        var batchId = Guid.NewGuid();
        var m1 = StockMovement.CreateOpeningBalance(
            WarehouseId, ProductId, VariantA, "SKU-A", 10m, 10m, batchId, Timestamp, ActorUserId, cost: null);
        var batch = OpeningBalanceBatch.Create(batchId, WarehouseId, "OB-20260510-NOCOST01", Timestamp, ActorUserId, [m1]);

        Assert.Throws<InvalidInventoryCostStateException>(() =>
            InventoryPostingBuilder.BuildOpeningBalanceBatchRequest(batch, Timestamp, ActorUserId));
    }

    [Fact]
    public void BuildManualAdjustmentRequest_Increase_DebitsInventoryAndCreditsSurplus()
    {
        var movement = StockMovement.CreateManualAdjustment(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Increase, 4m, 14m, "Found boxes", Timestamp, ActorUserId,
            cost: new StockMovementCostResult(14m, 75m, 300.00m, 1050.00m));

        var request = InventoryPostingBuilder.BuildManualAdjustmentRequest(movement, Timestamp, ActorUserId);

        Assert.NotNull(request);
        Assert.Equal(JournalEntryType.Automatic, request.EntryType);
        Assert.Equal(InventoryPostingKeys.SourceModule, request.SourceModule);
        Assert.Equal(InventoryPostingKeys.ManualAdjustmentDocType, request.SourceDocumentType);
        Assert.Equal(movement.Id, request.SourceDocumentId);
        Assert.Null(request.SourceDocumentNumber);
        Assert.Equal(InventoryPostingKeys.ManualAdjustment, request.PostingKey);
        AssertBalancedMappingOnly(request, 300.00m);
        AssertLine(request, AccountingMappingKeys.Inventory, 300.00m, 0m);
        AssertLine(request, AccountingMappingKeys.InventorySurplus, 0m, 300.00m);
    }

    [Theory]
    [InlineData(null, AccountingMappingKeys.InventoryShortage)]
    [InlineData(AdjustmentCategory.Shortage, AccountingMappingKeys.InventoryShortage)]
    [InlineData(AdjustmentCategory.WriteOff, AccountingMappingKeys.InventoryAdjustment)]
    public void BuildManualAdjustmentRequest_Decrease_RoutesByAdjustmentCategory(
        AdjustmentCategory? category,
        string expectedDebitKey)
    {
        var movement = StockMovement.CreateManualAdjustment(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Decrease, 2m, 8m, "Adjustment", Timestamp, ActorUserId,
            cost: new StockMovementCostResult(8m, 90m, 180.00m, 720.00m),
            adjustmentCategory: category);

        var request = InventoryPostingBuilder.BuildManualAdjustmentRequest(movement, Timestamp, ActorUserId);

        Assert.NotNull(request);
        Assert.Equal(InventoryPostingKeys.ManualAdjustment, request.PostingKey);
        AssertBalancedMappingOnly(request, 180.00m);
        AssertLine(request, expectedDebitKey, 180.00m, 0m);
        AssertLine(request, AccountingMappingKeys.Inventory, 0m, 180.00m);
    }

    [Fact]
    public void BuildManualAdjustmentRequest_ReturnsNull_WhenTotalCostIsZero()
    {
        var movement = StockMovement.CreateManualAdjustment(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Increase, 1m, 1m, "Zero cost", Timestamp, ActorUserId,
            cost: new StockMovementCostResult(1m, 0m, 0m, 0m));

        var request = InventoryPostingBuilder.BuildManualAdjustmentRequest(movement, Timestamp, ActorUserId);

        Assert.Null(request);
    }

    [Fact]
    public void BuildManualAdjustmentRequest_Throws_ForWrongSourceTypeOrMissingCost()
    {
        var sessionId = Guid.NewGuid();
        var stocktakeMovement = StockMovement.CreateStocktakeVariance(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Increase, 1m, 5m, sessionId, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(5m, 10m, 10m, 50m));
        var uncostedManual = StockMovement.CreateManualAdjustment(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Decrease, 1m, 4m, "Missing cost", Timestamp, ActorUserId,
            cost: null);

        Assert.Throws<InvalidOperationException>(() =>
            InventoryPostingBuilder.BuildManualAdjustmentRequest(stocktakeMovement, Timestamp, ActorUserId));
        Assert.Throws<InvalidInventoryCostStateException>(() =>
            InventoryPostingBuilder.BuildManualAdjustmentRequest(uncostedManual, Timestamp, ActorUserId));
    }

    [Fact]
    public void BuildStocktakeRequests_ReturnsZero_WhenNoPositiveCostMovements()
    {
        var session = CreateDraftSession();
        var zeroCostSurplus = StockMovement.CreateStocktakeVariance(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Increase, 1m, 1m, session.Id, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(1m, 0m, 0m, 0m));

        Assert.Empty(InventoryPostingBuilder.BuildStocktakeRequests(session, [], Timestamp, ActorUserId));
        Assert.Empty(InventoryPostingBuilder.BuildStocktakeRequests(session, [zeroCostSurplus], Timestamp, ActorUserId));
    }

    [Fact]
    public void BuildStocktakeRequests_ReturnsSingleSurplusOrSingleShortageRequest()
    {
        var session = CreateDraftSession();
        var surplus = StockMovement.CreateStocktakeVariance(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Increase, 2m, 12m, session.Id, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(12m, 50m, 100.00m, 600.00m));
        var shortage = StockMovement.CreateStocktakeVariance(
            WarehouseId, ProductId, VariantB, "SKU-B",
            StockMovementDirection.Decrease, 3m, 7m, session.Id, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(7m, 40m, 120.00m, 280.00m));

        var surplusOnly = InventoryPostingBuilder.BuildStocktakeRequests(session, [surplus], Timestamp, ActorUserId);
        var surplusReq = Assert.Single(surplusOnly);
        Assert.Equal(InventoryPostingKeys.StocktakeSurplus, surplusReq.PostingKey);
        Assert.Equal(session.Id, surplusReq.SourceDocumentId);
        Assert.Equal(session.ReferenceNumber, surplusReq.SourceDocumentNumber);
        AssertBalancedMappingOnly(surplusReq, 100.00m);
        AssertLine(surplusReq, AccountingMappingKeys.Inventory, 100.00m, 0m);
        AssertLine(surplusReq, AccountingMappingKeys.InventorySurplus, 0m, 100.00m);

        var shortageOnly = InventoryPostingBuilder.BuildStocktakeRequests(session, [shortage], Timestamp, ActorUserId);
        var shortageReq = Assert.Single(shortageOnly);
        Assert.Equal(InventoryPostingKeys.StocktakeShortage, shortageReq.PostingKey);
        Assert.Equal(session.Id, shortageReq.SourceDocumentId);
        Assert.Equal(session.ReferenceNumber, shortageReq.SourceDocumentNumber);
        AssertBalancedMappingOnly(shortageReq, 120.00m);
        AssertLine(shortageReq, AccountingMappingKeys.InventoryShortage, 120.00m, 0m);
        AssertLine(shortageReq, AccountingMappingKeys.Inventory, 0m, 120.00m);
    }

    [Fact]
    public void BuildStocktakeRequests_ReturnsTwoSeparateBalancedRequests_WhenBothSurplusAndShortageExist()
    {
        var session = CreateDraftSession();
        var s1 = StockMovement.CreateStocktakeVariance(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Increase, 2m, 12m, session.Id, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(12m, 50m, 100.25m, 600.25m));
        var s2 = StockMovement.CreateStocktakeVariance(
            WarehouseId, ProductId, VariantB, "SKU-B",
            StockMovementDirection.Increase, 1m, 6m, session.Id, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(6m, 49.75m, 49.75m, 298.50m));
        var sh1 = StockMovement.CreateStocktakeVariance(
            WarehouseId, ProductId, VariantB, "SKU-B",
            StockMovementDirection.Decrease, 3m, 3m, session.Id, Timestamp, ActorUserId,
            cost: new StockMovementCostResult(3m, 70m, 210.00m, 210.00m));

        var requests = InventoryPostingBuilder.BuildStocktakeRequests(session, [s1, s2, sh1], Timestamp, ActorUserId);

        Assert.Equal(2, requests.Count);
        Assert.All(requests, r =>
        {
            Assert.Equal(InventoryPostingKeys.SourceModule, r.SourceModule);
            Assert.Equal(InventoryPostingKeys.StocktakeSessionDocType, r.SourceDocumentType);
            Assert.Equal(session.Id, r.SourceDocumentId);
            Assert.Equal(session.ReferenceNumber, r.SourceDocumentNumber);
            Assert.Equal(JournalEntryType.Automatic, r.EntryType);
        });

        Assert.Equal(InventoryPostingKeys.StocktakeSurplus, requests[0].PostingKey);
        AssertBalancedMappingOnly(requests[0], 150.00m);
        AssertLine(requests[0], AccountingMappingKeys.Inventory, 150.00m, 0m);
        AssertLine(requests[0], AccountingMappingKeys.InventorySurplus, 0m, 150.00m);

        Assert.Equal(InventoryPostingKeys.StocktakeShortage, requests[1].PostingKey);
        AssertBalancedMappingOnly(requests[1], 210.00m);
        AssertLine(requests[1], AccountingMappingKeys.InventoryShortage, 210.00m, 0m);
        AssertLine(requests[1], AccountingMappingKeys.Inventory, 0m, 210.00m);
    }

    [Fact]
    public void BuildStocktakeRequests_Throws_OnSessionMismatchOrMissingCost()
    {
        var session = CreateDraftSession();
        var otherSessionMovement = StockMovement.CreateStocktakeVariance(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Increase, 1m, 5m, Guid.NewGuid(), Timestamp, ActorUserId,
            cost: new StockMovementCostResult(5m, 10m, 10m, 50m));
        var uncostedMovement = StockMovement.CreateStocktakeVariance(
            WarehouseId, ProductId, VariantA, "SKU-A",
            StockMovementDirection.Decrease, 1m, 4m, session.Id, Timestamp, ActorUserId,
            cost: null);

        Assert.Throws<InvalidOperationException>(() =>
            InventoryPostingBuilder.BuildStocktakeRequests(session, [otherSessionMovement], Timestamp, ActorUserId));
        Assert.Throws<InvalidInventoryCostStateException>(() =>
            InventoryPostingBuilder.BuildStocktakeRequests(session, [uncostedMovement], Timestamp, ActorUserId));
    }

    private static StocktakeSession CreateDraftSession()
    {
        var sessionId = Guid.NewGuid();
        var line = StocktakeLine.Create(sessionId, ProductId, VariantA, 10m);
        return StocktakeSession.CreateDraft(sessionId, WarehouseId, "ST-20260510-ABCD1234", Timestamp, ActorUserId, [line], "Cycle count");
    }

    private static void AssertBalancedMappingOnly(JournalPostingRequest request, decimal expectedTotal)
    {
        Assert.All(request.Lines, line =>
        {
            Assert.Null(line.AccountId);
            Assert.False(string.IsNullOrWhiteSpace(line.MappingKey));
            Assert.True((line.Debit > 0m) ^ (line.Credit > 0m));
        });

        Assert.Equal(expectedTotal, request.Lines.Sum(l => l.Debit));
        Assert.Equal(expectedTotal, request.Lines.Sum(l => l.Credit));
    }

    private static void AssertLine(JournalPostingRequest request, string mappingKey, decimal debit, decimal credit)
    {
        var line = Assert.Single(request.Lines, l => l.MappingKey == mappingKey);
        Assert.Equal(debit, line.Debit);
        Assert.Equal(credit, line.Credit);
    }
}
