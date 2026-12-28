using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;

namespace ClothingStoreERP.UnitTests.Inventory;

public sealed class InventoryUseCasesTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
    private const string AdminUserId = "admin-user-1";

    [Fact]
    public async Task SearchBalancesDefaultsToPageSize25NormalizesSkuAndRejectsInvalidPaging()
    {
        var store = new FakeInventoryStore();
        var useCases = new InventoryUseCases(store, new FixedTimeProvider(FixedNow));

        var ok = await useCases.SearchBalancesAsync(new StockBalanceSearchCriteria(Sku: "  sku-01  "));
        Assert.Equal(InventoryOutcome.Succeeded, ok.Outcome);
        Assert.NotNull(store.LastBalanceCriteria);
        Assert.Equal("sku-01", store.LastBalanceCriteria!.Sku);
        Assert.Equal(25, store.LastBalanceCriteria.PageSize);
        Assert.Equal(1, store.LastBalanceCriteria.PageNumber);
        Assert.False(store.LastBalanceCriteria.IncludeInactive);

        var badPage = await useCases.SearchBalancesAsync(new StockBalanceSearchCriteria(PageNumber: 0, PageSize: 101));
        Assert.Equal(InventoryOutcome.ValidationFailed, badPage.Outcome);
        Assert.Contains(badPage.Errors!, e => e.Code == "InvalidPageNumber");
        Assert.Contains(badPage.Errors!, e => e.Code == "InvalidPageSize");
    }

    [Fact]
    public async Task SearchMovementsValidatesDateRangeAndEnums()
    {
        var store = new FakeInventoryStore();
        var useCases = new InventoryUseCases(store, new FixedTimeProvider(FixedNow));

        var badRange = await useCases.SearchMovementsAsync(new StockMovementSearchCriteria(
            FromUtc: FixedNow.AddDays(1),
            ToUtc: FixedNow,
            MovementType: (StockMovementType)99));

        Assert.Equal(InventoryOutcome.ValidationFailed, badRange.Outcome);
        Assert.Contains(badRange.Errors!, e => e.Code == "InvalidDateRange");
        Assert.Contains(badRange.Errors!, e => e.Code == "InvalidMovementType");
        Assert.Equal(0, store.CallCount);
    }

    [Fact]
    public async Task PostManualAdjustmentValidatesInputsAndUsesSingleTimeProviderTimestamp()
    {
        var store = new FakeInventoryStore();
        var time = new CountingTimeProvider(FixedNow);
        var useCases = new InventoryUseCases(store, time);
        var variantId = Guid.NewGuid();

        var invalid = await useCases.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(variantId, StockMovementDirection.Decrease, 1.2345m, "   ", "note"),
            "   ");

        Assert.Equal(InventoryOutcome.ValidationFailed, invalid.Outcome);
        Assert.Contains(invalid.Errors!, e => e.Code == "UserIdRequired");
        Assert.Contains(invalid.Errors!, e => e.Code == "QuantityScale");
        Assert.Contains(invalid.Errors!, e => e.Code == "ReasonRequired");
        Assert.Equal(0, time.GetUtcNowCalls);
        Assert.Equal(0, store.CallCount);

        var valid = await useCases.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(variantId, StockMovementDirection.Increase, 2.500m, "  Stock found  ", "  Shelf B  ", TotalValue: 250m),
            "  " + AdminUserId + "  ");

        Assert.Equal(InventoryOutcome.Succeeded, valid.Outcome);
        Assert.Equal(1, time.GetUtcNowCalls);
        Assert.Equal(FixedNow, store.LastTimestampUtc);
        Assert.Equal("Stock found", store.LastAdjustmentInput!.Reason);
        Assert.Equal("Shelf B", store.LastAdjustmentInput.Notes);
        Assert.Equal(AdminUserId, store.LastUserId);
    }

    [Fact]
    public async Task PostManualAdjustmentPropagatesInsufficientStockAndDefaultWarehouseMissing()
    {
        var variantId = Guid.NewGuid();
        var store = new FakeInventoryStore
        {
            AdjustmentResult = InventoryResult<Guid>.InsufficientStock("SKU-BLK-M", 5.500m, 2.250m)
        };
        var useCases = new InventoryUseCases(store, new FixedTimeProvider(FixedNow));

        var insufficient = await useCases.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(variantId, StockMovementDirection.Decrease, 5.500m, "Damaged"),
            AdminUserId);

        Assert.Equal(InventoryOutcome.InsufficientStock, insufficient.Outcome);
        var error = Assert.Single(insufficient.Errors!);
        Assert.Equal("SKU-BLK-M", error.Sku);
        Assert.Equal(5.500m, error.RequestedQuantity);
        Assert.Equal(2.250m, error.AvailableQuantity);

        store.AdjustmentResult = InventoryResult<Guid>.Failure("DefaultWarehouseMissing");
        var missingWarehouse = await useCases.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(variantId, StockMovementDirection.Increase, 1m, "Found", TotalValue: 100m),
            AdminUserId);

        Assert.Equal(InventoryOutcome.Failure, missingWarehouse.Outcome);
        Assert.Equal("DefaultWarehouseMissing", Assert.Single(missingWarehouse.Errors!).Code);
    }

    [Fact]
    public async Task CreateAndUpdateWarehouseValidateFieldsAndNormalizeOptionalResponsibleUser()
    {
        var store = new FakeInventoryStore();
        var useCases = new InventoryUseCases(store, TimeProvider.System);

        var invalidCreate = await useCases.CreateWarehouseAsync(new CreateWarehouseInput("  ", "  ", new string('U', Warehouse.UserIdMaxLength + 1)));
        Assert.Equal(InventoryOutcome.ValidationFailed, invalidCreate.Outcome);
        Assert.Equal(3, invalidCreate.Errors!.Count);
        Assert.Equal(0, store.CallCount);

        var validCreate = await useCases.CreateWarehouseAsync(new CreateWarehouseInput("  wh-2  ", "  مخزن فرعي  ", "   "));
        Assert.Equal(InventoryOutcome.Succeeded, validCreate.Outcome);
        Assert.Equal("wh-2", store.LastCreateWarehouseInput!.Code);
        Assert.Equal("مخزن فرعي", store.LastCreateWarehouseInput.Name);
        Assert.Null(store.LastCreateWarehouseInput.ResponsibleUserId);

        var emptyUpdate = await useCases.UpdateWarehouseAsync(new UpdateWarehouseInput(Guid.Empty, "WH-2", "Name", null));
        Assert.Equal(InventoryOutcome.NotFound, emptyUpdate.Outcome);

        var validUpdate = await useCases.UpdateWarehouseAsync(new UpdateWarehouseInput(Guid.NewGuid(), "  WH-2  ", "  Updated  ", "  user-1  "));
        Assert.Equal(InventoryOutcome.Succeeded, validUpdate.Outcome);
        Assert.Equal("WH-2", store.LastUpdateWarehouseInput!.Code);
        Assert.Equal("Updated", store.LastUpdateWarehouseInput.Name);
        Assert.Equal("user-1", store.LastUpdateWarehouseInput.ResponsibleUserId);
    }

    [Fact]
    public async Task CreateStockTransferValidatesDifferentWarehousesAndLines()
    {
        var store = new FakeInventoryStore();
        var useCases = new InventoryUseCases(store, TimeProvider.System);
        var whId = Guid.NewGuid();
        var varId = Guid.NewGuid();

        var sameWh = await useCases.CreateStockTransferAsync(
            new CreateStockTransferInput(whId, whId, new DateOnly(2026, 12, 26), [new StockTransferLineInput(varId, 2m)]),
            "admin-1");
        Assert.Equal(InventoryOutcome.ValidationFailed, sameWh.Outcome);
        Assert.Contains(sameWh.Errors!, e => e.Code == "SameSourceAndDestinationWarehouse");

        var valid = await useCases.CreateStockTransferAsync(
            new CreateStockTransferInput(whId, Guid.NewGuid(), new DateOnly(2026, 12, 26), [new StockTransferLineInput(varId, 2m)], PostImmediately: true),
            "admin-1");
        Assert.Equal(InventoryOutcome.Succeeded, valid.Outcome);
        Assert.Equal(2, store.CallCount); // draft + post
    }

    [Fact]
    public async Task PostOpeningBalanceBatchValidatesEmptyDuplicateAndScaleAndStampsSingleTimestamp()
    {
        var store = new FakeInventoryStore();
        var time = new CountingTimeProvider(FixedNow);
        var useCases = new InventoryUseCases(store, time);

        var empty = await useCases.PostOpeningBalanceBatchAsync(new CreateOpeningBalanceBatchInput([]), AdminUserId);
        Assert.Equal(InventoryOutcome.ValidationFailed, empty.Outcome);
        Assert.Contains(empty.Errors!, e => e.Code == "AtLeastOneLine");

        var variantId = Guid.NewGuid();
        var duplicate = await useCases.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput([
                new OpeningBalanceLineInput(variantId, 1m),
                new OpeningBalanceLineInput(variantId, 0m)
            ]),
            AdminUserId);

        Assert.Equal(InventoryOutcome.ValidationFailed, duplicate.Outcome);
        Assert.Contains(duplicate.Errors!, e => e.Code == "DuplicateVariantLine");
        Assert.Contains(duplicate.Errors!, e => e.Code == "QuantityPositive");
        Assert.Equal(0, time.GetUtcNowCalls);

        var valid = await useCases.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput(
                [new OpeningBalanceLineInput(variantId, 10.125m, TotalValue: 1012.50m), new OpeningBalanceLineInput(Guid.NewGuid(), 3.000m, TotalValue: 300.00m)],
                "   "),
            AdminUserId);

        Assert.Equal(InventoryOutcome.Succeeded, valid.Outcome);
        Assert.Equal(1, time.GetUtcNowCalls);
        Assert.Equal(FixedNow, store.LastTimestampUtc);
        Assert.Null(store.LastOpeningBalanceInput!.Notes);
    }

    [Fact]
    public async Task PostOpeningBalanceBatchPropagatesInactiveOpeningExistsAndMismatchErrors()
    {
        var variantId = Guid.NewGuid();
        var store = new FakeInventoryStore();
        var useCases = new InventoryUseCases(store, new FixedTimeProvider(FixedNow));

        store.OpeningBalanceResult = InventoryResult<Guid>.Validation(
            new InventoryError("InactiveSkuNotAllowedForOpeningBalance", "Lines[0].ProductVariantId", Sku: "SKU-OLD"));
        var inactive = await useCases.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(variantId, 1m, TotalValue: 100m)]),
            AdminUserId);
        Assert.Equal("InactiveSkuNotAllowedForOpeningBalance", Assert.Single(inactive.Errors!).Code);

        store.OpeningBalanceResult = new InventoryResult<Guid>(
            InventoryOutcome.Conflict,
            default,
            [new InventoryError("OpeningBalanceExists", Sku: "SKU-DUP")]);
        var exists = await useCases.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(variantId, 1m, TotalValue: 100m)]),
            AdminUserId);
        Assert.Equal(InventoryOutcome.Conflict, exists.Outcome);
        Assert.Equal("OpeningBalanceExists", Assert.Single(exists.Errors!).Code);

        store.OpeningBalanceResult = InventoryResult<Guid>.Validation(
            new InventoryError("ProductVariantMismatch", "Lines[0].ProductId"));
        var mismatch = await useCases.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(variantId, 1m, Guid.NewGuid(), TotalValue: 100m)]),
            AdminUserId);
        Assert.Equal("ProductVariantMismatch", Assert.Single(mismatch.Errors!).Code);
    }

    [Fact]
    public async Task StocktakeWorkflowValidatesScopeCountsAndPropagatesDriftWithSingleTimestamp()
    {
        var store = new FakeInventoryStore();
        var time = new CountingTimeProvider(FixedNow);
        var useCases = new InventoryUseCases(store, time);

        // Subset scope without any selector rejected.
        var badScope = await useCases.CreateStocktakeDraftAsync(
            new CreateStocktakeInput(StocktakeScopeType.Subset),
            AdminUserId);
        Assert.Equal(InventoryOutcome.ValidationFailed, badScope.Outcome);
        Assert.Contains(badScope.Errors!, e => e.Code == "InvalidStocktakeScope");

        // AllActive draft creation uses TimeProvider once.
        var draft = await useCases.CreateStocktakeDraftAsync(
            new CreateStocktakeInput(StocktakeScopeType.AllActive, Notes: "  Monthly count  "),
            AdminUserId);
        Assert.Equal(InventoryOutcome.Succeeded, draft.Outcome);
        Assert.Equal(1, time.GetUtcNowCalls);
        Assert.Equal(FixedNow, store.LastTimestampUtc);
        Assert.Equal("Monthly count", store.LastStocktakeInput!.Notes);

        // SaveStocktakeCounts allows zero, rejects negative & scale > 3 & duplicates.
        var sessionId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var badCounts = await useCases.SaveStocktakeCountsAsync(new SaveStocktakeCountsInput(
            sessionId,
            [
                new StocktakeCountLineInput(variantId, -0.5m),
                new StocktakeCountLineInput(variantId, 1.2345m)
            ]));
        Assert.Equal(InventoryOutcome.ValidationFailed, badCounts.Outcome);
        Assert.Contains(badCounts.Errors!, e => e.Code == "PhysicalQuantityNonNegative");
        Assert.Contains(badCounts.Errors!, e => e.Code == "DuplicateVariantLine");
        Assert.Contains(badCounts.Errors!, e => e.Code == "QuantityScale");

        var zeroCount = await useCases.SaveStocktakeCountsAsync(new SaveStocktakeCountsInput(
            sessionId,
            [new StocktakeCountLineInput(variantId, 0m, "  Shelf empty  ")]));
        Assert.Equal(InventoryOutcome.Succeeded, zeroCount.Outcome);
        Assert.Equal("Shelf empty", store.LastSaveCountsInput!.Lines[0].Notes);

        // Drift conflict propagates cleanly with captured and live quantities.
        store.PostStocktakeResult = new InventoryResult(
            InventoryOutcome.Conflict,
            [new InventoryError("StocktakeBalanceDrifted", Sku: "SKU-1", AvailableQuantity: 7.500m, CapturedQuantity: 5.000m)]);
        var drifted = await useCases.PostStocktakeAsync(sessionId, AdminUserId);
        Assert.Equal(InventoryOutcome.Conflict, drifted.Outcome);
        var driftError = Assert.Single(drifted.Errors!);
        Assert.Equal("StocktakeBalanceDrifted", driftError.Code);
        Assert.Equal(5.000m, driftError.CapturedQuantity);
        Assert.Equal(7.500m, driftError.AvailableQuantity);
        Assert.Equal(2, time.GetUtcNowCalls);

        // Cancel uses TimeProvider once.
        var cancelled = await useCases.CancelStocktakeAsync(sessionId, AdminUserId);
        Assert.Equal(InventoryOutcome.Succeeded, cancelled.Outcome);
        Assert.Equal(3, time.GetUtcNowCalls);
    }

    [Fact]
    public async Task QueriesAndCommandsConvertNullSuccessValuesAndCancellationSafely()
    {
        var store = new FakeInventoryStore
        {
            ProductStockResult = new InventoryResult<ProductStockResult>(InventoryOutcome.Succeeded, null),
            ThrowCancellation = true
        };
        var useCases = new InventoryUseCases(store, new FixedTimeProvider(FixedNow));

        // Ensure cancellation returns Cancelled outcome.
        var cancelled = await useCases.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(Guid.NewGuid(), StockMovementDirection.Increase, 1m, "Reason", TotalValue: 50m),
            AdminUserId);
        Assert.Equal(InventoryOutcome.Cancelled, cancelled.Outcome);

        // Null value with Succeeded outcome is mapped to InventoryPersistenceFailure.
        store.ThrowCancellation = false;
        var nullValue = await useCases.GetProductStockAsync(Guid.NewGuid());
        Assert.Equal(InventoryOutcome.Failure, nullValue.Outcome);
        Assert.Equal("InventoryPersistenceFailure", Assert.Single(nullValue.Errors!).Code);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CountingTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public int GetUtcNowCalls { get; private set; }

        public override DateTimeOffset GetUtcNow()
        {
            GetUtcNowCalls++;
            return now;
        }
    }

    private sealed class FakeInventoryStore : IInventoryStore
    {
        public int CallCount { get; private set; }
        public bool ThrowCancellation { get; set; }
        public DateTimeOffset? LastTimestampUtc { get; private set; }
        public string? LastUserId { get; private set; }
        public StockBalanceSearchCriteria? LastBalanceCriteria { get; private set; }
        public ManualAdjustmentInput? LastAdjustmentInput { get; private set; }
        public CreateOpeningBalanceBatchInput? LastOpeningBalanceInput { get; private set; }
        public CreateStocktakeInput? LastStocktakeInput { get; private set; }
        public SaveStocktakeCountsInput? LastSaveCountsInput { get; private set; }

        public InventoryResult<Guid> AdjustmentResult { get; set; } = InventoryResult<Guid>.Success(Guid.NewGuid());
        public InventoryResult<Guid> OpeningBalanceResult { get; set; } = InventoryResult<Guid>.Success(Guid.NewGuid());
        public InventoryResult<ProductStockResult> ProductStockResult { get; set; } = InventoryResult<ProductStockResult>.NotFound("ProductNotFound");
        public InventoryResult PostStocktakeResult { get; set; } = InventoryResult.Success();

        public Task<InventoryResult<WarehouseOptionResult?>> GetDefaultWarehouseAsync(CancellationToken cancellationToken) =>
            Task.FromResult(InventoryResult<WarehouseOptionResult?>.Success(null));

        public Task<InventoryResult<IReadOnlyList<WarehouseSummaryResult>>> ListWarehousesAsync(CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<IReadOnlyList<WarehouseSummaryResult>>.Success([]));
        }

        public Task<InventoryResult<WarehouseSummaryResult>> GetWarehouseAsync(Guid warehouseId, CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<WarehouseSummaryResult>.NotFound("WarehouseNotFound"));
        }

        public Task<InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>> ListWarehouseResponsibleUserOptionsAsync(string? includeUserId, CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>.Success([]));
        }

        public CreateWarehouseInput? LastCreateWarehouseInput { get; private set; }
        public UpdateWarehouseInput? LastUpdateWarehouseInput { get; private set; }

        public Task<InventoryResult<Guid>> CreateWarehouseAsync(CreateWarehouseInput input, CancellationToken cancellationToken)
        {
            CallCount++;
            LastCreateWarehouseInput = input;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<Guid>.Success(Guid.NewGuid()));
        }

        public Task<InventoryResult> UpdateWarehouseAsync(UpdateWarehouseInput input, CancellationToken cancellationToken)
        {
            CallCount++;
            LastUpdateWarehouseInput = input;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult.Success());
        }

        public Task<InventoryResult> SetWarehouseActiveAsync(Guid warehouseId, bool isActive, CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult.Success());
        }

        public Task<InventoryResult> SetDefaultWarehouseAsync(Guid warehouseId, CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult.Success());
        }

        public Task<InventoryResult<PagedResult<StockTransferSummaryResult>>> ListStockTransfersAsync(StockTransferStatus? status, Guid? warehouseId, int pageNumber, int pageSize, CancellationToken cancellationToken) =>
            Task.FromResult(InventoryResult<PagedResult<StockTransferSummaryResult>>.Success(new PagedResult<StockTransferSummaryResult>([], pageNumber, pageSize, 0)));

        public Task<InventoryResult<StockTransferDetailResult>> GetStockTransferAsync(Guid transferId, CancellationToken cancellationToken) =>
            Task.FromResult(InventoryResult<StockTransferDetailResult>.NotFound("StockTransferNotFound"));

        public Task<InventoryResult<Guid>> CreateStockTransferDraftAsync(CreateStockTransferInput input, string createdByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(InventoryResult<Guid>.Success(Guid.NewGuid()));
        }

        public Task<InventoryResult> ExecuteStockTransferPostingAsync(Guid transferId, string postedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(InventoryResult.Success());
        }

        public Task<InventoryResult> CancelStockTransferAsync(Guid transferId, string cancelledByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(InventoryResult.Success());
        }

        public Task<InventoryResult<PagedResult<VariantStockResult>>> SearchBalancesAsync(StockBalanceSearchCriteria criteria, CancellationToken cancellationToken)
        {
            CallCount++;
            LastBalanceCriteria = criteria;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<PagedResult<VariantStockResult>>.Success(
                new PagedResult<VariantStockResult>([], criteria.PageNumber, criteria.PageSize, 0)));
        }

        public Task<InventoryResult<ProductStockResult>> GetProductStockAsync(Guid productId, CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(ProductStockResult);
        }

        public Task<InventoryResult<VariantStockResult>> GetVariantStockAsync(Guid variantId, CancellationToken cancellationToken, Guid? warehouseId = null)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<VariantStockResult>.NotFound("VariantNotFound"));
        }

        public Task<InventoryResult<PagedResult<StockMovementResult>>> SearchMovementsAsync(StockMovementSearchCriteria criteria, CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<PagedResult<StockMovementResult>>.Success(
                new PagedResult<StockMovementResult>([], criteria.PageNumber, criteria.PageSize, 0)));
        }

        public Task<InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>> ListOpeningBalanceBatchesAsync(int pageNumber, int pageSize, CancellationToken cancellationToken, Guid? warehouseId = null)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>.Success(
                new PagedResult<OpeningBalanceBatchSummaryResult>([], pageNumber, pageSize, 0)));
        }

        public Task<InventoryResult<OpeningBalanceBatchDetailResult>> GetOpeningBalanceBatchAsync(Guid batchId, CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<OpeningBalanceBatchDetailResult>.NotFound("OpeningBalanceBatchNotFound"));
        }

        public Task<InventoryResult<PagedResult<StocktakeSessionSummaryResult>>> ListStocktakeSessionsAsync(StocktakeStatus? status, int pageNumber, int pageSize, CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<PagedResult<StocktakeSessionSummaryResult>>.Success(
                new PagedResult<StocktakeSessionSummaryResult>([], pageNumber, pageSize, 0)));
        }

        public Task<InventoryResult<StocktakeSessionDetailResult>> GetStocktakeSessionAsync(Guid sessionId, CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<StocktakeSessionDetailResult>.NotFound("StocktakeNotFound"));
        }

        public Task<InventoryResult<Guid>> ExecuteManualAdjustmentAsync(ManualAdjustmentInput input, string performedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken)
        {
            CallCount++;
            LastAdjustmentInput = input;
            LastUserId = performedByUserId;
            LastTimestampUtc = operationTimestampUtc;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(AdjustmentResult);
        }

        public Task<InventoryResult<Guid>> ExecuteOpeningBalanceBatchAsync(CreateOpeningBalanceBatchInput input, string performedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken)
        {
            CallCount++;
            LastOpeningBalanceInput = input;
            LastUserId = performedByUserId;
            LastTimestampUtc = operationTimestampUtc;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(OpeningBalanceResult);
        }

        public Task<InventoryResult<Guid>> CreateStocktakeDraftAsync(CreateStocktakeInput input, string startedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken)
        {
            CallCount++;
            LastStocktakeInput = input;
            LastUserId = startedByUserId;
            LastTimestampUtc = operationTimestampUtc;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult<Guid>.Success(Guid.NewGuid()));
        }

        public Task<InventoryResult> SaveStocktakeCountsAsync(SaveStocktakeCountsInput input, CancellationToken cancellationToken)
        {
            CallCount++;
            LastSaveCountsInput = input;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult.Success());
        }

        public Task<InventoryResult> RefreshStocktakeSnapshotsAsync(Guid sessionId, CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult.Success());
        }

        public Task<InventoryResult> ExecuteStocktakePostingAsync(Guid sessionId, string postedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken)
        {
            CallCount++;
            LastUserId = postedByUserId;
            LastTimestampUtc = operationTimestampUtc;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(PostStocktakeResult);
        }

        public Task<InventoryResult> CancelStocktakeAsync(Guid sessionId, string cancelledByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken)
        {
            CallCount++;
            LastUserId = cancelledByUserId;
            LastTimestampUtc = operationTimestampUtc;
            if (ThrowCancellation) throw new OperationCanceledException();
            return Task.FromResult(InventoryResult.Success());
        }
    }
}
