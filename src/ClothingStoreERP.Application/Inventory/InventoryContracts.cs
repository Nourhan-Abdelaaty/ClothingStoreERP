using ClothingStoreERP.Domain.Inventory;

namespace ClothingStoreERP.Application.Inventory;

public static class InventoryDefaults
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
}

public enum InventoryOutcome
{
    Succeeded,
    ValidationFailed,
    InsufficientStock,
    Conflict,
    NotFound,
    Failure,
    Cancelled
}

public enum StockFilterState
{
    All = 0,
    InStock = 1,
    OutOfStock = 2
}

public enum StocktakeScopeType
{
    AllActive = 1,
    Subset = 2
}

public sealed record InventoryError(
    string Code,
    string? Field = null,
    string? Message = null,
    string? Sku = null,
    decimal? RequestedQuantity = null,
    decimal? AvailableQuantity = null,
    decimal? CapturedQuantity = null);

public sealed record InventoryResult(InventoryOutcome Outcome, IReadOnlyList<InventoryError>? Errors = null)
{
    public static InventoryResult Success() => new(InventoryOutcome.Succeeded);

    public static InventoryResult Validation(params InventoryError[] errors) =>
        new(InventoryOutcome.ValidationFailed, errors);

    public static InventoryResult InsufficientStock(
        string sku,
        decimal requestedQuantity,
        decimal availableQuantity,
        string? field = null,
        string? message = null) =>
        new(
            InventoryOutcome.InsufficientStock,
            [new InventoryError(
                "InsufficientStock",
                field,
                message ?? $"Insufficient stock for SKU '{sku}'. Requested: {requestedQuantity}, available: {availableQuantity}.",
                sku,
                requestedQuantity,
                availableQuantity)]);

    public static InventoryResult Conflict(string code, string? field = null, string? message = null) =>
        new(InventoryOutcome.Conflict, [new InventoryError(code, field, message)]);

    public static InventoryResult NotFound(string code, string? field = null, string? message = null) =>
        new(InventoryOutcome.NotFound, [new InventoryError(code, field, message)]);

    public static InventoryResult Failure(string code, string? message = null) =>
        new(InventoryOutcome.Failure, [new InventoryError(code, null, message)]);

    public static InventoryResult Cancelled() => new(InventoryOutcome.Cancelled);
}

public sealed record InventoryResult<T>(
    InventoryOutcome Outcome,
    T? Value = default,
    IReadOnlyList<InventoryError>? Errors = null)
{
    public static InventoryResult<T> Success(T value) => new(InventoryOutcome.Succeeded, value);

    public static InventoryResult<T> Validation(params InventoryError[] errors) =>
        new(InventoryOutcome.ValidationFailed, default, errors);

    public static InventoryResult<T> InsufficientStock(
        string sku,
        decimal requestedQuantity,
        decimal availableQuantity,
        string? field = null,
        string? message = null) =>
        new(
            InventoryOutcome.InsufficientStock,
            default,
            [new InventoryError(
                "InsufficientStock",
                field,
                message ?? $"Insufficient stock for SKU '{sku}'. Requested: {requestedQuantity}, available: {availableQuantity}.",
                sku,
                requestedQuantity,
                availableQuantity)]);

    public static InventoryResult<T> Conflict(string code, string? field = null, string? message = null) =>
        new(InventoryOutcome.Conflict, default, [new InventoryError(code, field, message)]);

    public static InventoryResult<T> NotFound(string code, string? field = null, string? message = null) =>
        new(InventoryOutcome.NotFound, default, [new InventoryError(code, field, message)]);

    public static InventoryResult<T> Failure(string code, string? message = null) =>
        new(InventoryOutcome.Failure, default, [new InventoryError(code, null, message)]);

    public static InventoryResult<T> Cancelled() => new(InventoryOutcome.Cancelled);
}

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed record ManualAdjustmentInput(
    Guid ProductVariantId,
    StockMovementDirection Direction,
    decimal Quantity,
    string Reason,
    string? Notes = null,
    Guid? ProductId = null,
    decimal? TotalValue = null,
    AdjustmentCategory? AdjustmentCategory = null);

public sealed record OpeningBalanceLineInput(
    Guid ProductVariantId,
    decimal Quantity,
    Guid? ProductId = null,
    decimal? TotalValue = null);

public sealed record CreateOpeningBalanceBatchInput(
    IReadOnlyList<OpeningBalanceLineInput> Lines,
    string? Notes = null);

public sealed record CreateStocktakeInput(
    StocktakeScopeType ScopeType,
    IReadOnlyList<Guid>? ProductIds = null,
    IReadOnlyList<Guid>? CategoryIds = null,
    IReadOnlyList<Guid>? BrandIds = null,
    IReadOnlyList<Guid>? ProductVariantIds = null,
    string? Notes = null);

public sealed record StocktakeCountLineInput(
    Guid ProductVariantId,
    decimal PhysicalQuantity,
    string? Notes = null,
    decimal? TotalValue = null);

public sealed record SaveStocktakeCountsInput(
    Guid SessionId,
    IReadOnlyList<StocktakeCountLineInput> Lines);

public sealed record StockBalanceSearchCriteria(
    string? Name = null,
    string? Size = null,
    string? Color = null,
    string? Sku = null,
    string? Barcode = null,
    Guid? CategoryId = null,
    Guid? BrandId = null,
    StockFilterState StockState = StockFilterState.All,
    bool IncludeInactive = false,
    int PageNumber = 1,
    int PageSize = InventoryDefaults.DefaultPageSize);

public sealed record StockMovementSearchCriteria(
    Guid? ProductId = null,
    Guid? ProductVariantId = null,
    string? Sku = null,
    string? Barcode = null,
    StockMovementType? MovementType = null,
    StockMovementDirection? Direction = null,
    StockMovementSource? SourceType = null,
    Guid? OpeningBalanceBatchId = null,
    Guid? StocktakeSessionId = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    string? PerformedByUserId = null,
    int PageNumber = 1,
    int PageSize = InventoryDefaults.DefaultPageSize);

public sealed record VariantStockResult(
    Guid ProductVariantId,
    Guid ProductId,
    string ProductName,
    string CategoryName,
    string? BrandName,
    string Sku,
    string? Barcode,
    string? Size,
    string? Color,
    bool ProductIsActive,
    bool VariantIsActive,
    decimal QuantityOnHand,
    DateTimeOffset? UpdatedAtUtc,
    decimal RemainingValue = 0m,
    decimal? AverageUnitCost = null,
    string? BaseUnitName = null);

public sealed record ProductStockResult(
    Guid ProductId,
    string ProductName,
    string CategoryName,
    string? BrandName,
    bool ProductIsActive,
    decimal TotalQuantityOnHand,
    IReadOnlyList<VariantStockResult> Variants);

public sealed record StockMovementResult(
    Guid Id,
    Guid WarehouseId,
    Guid ProductId,
    string ProductName,
    Guid ProductVariantId,
    string SkuSnapshot,
    string CurrentSku,
    StockMovementType MovementType,
    StockMovementDirection Direction,
    decimal Quantity,
    decimal SignedQuantityDelta,
    decimal BalanceAfter,
    StockMovementSource SourceType,
    string Reason,
    string? Notes,
    Guid? OpeningBalanceBatchId,
    Guid? StocktakeSessionId,
    DateTimeOffset OccurredAtUtc,
    string PerformedByUserId,
    string? PerformedByUserName,
    Guid? PurchaseInvoiceId = null,
    Guid? PurchaseReturnId = null,
    decimal? UnitCostSnapshot = null,
    decimal? TotalCost = null,
    decimal? ValueBalanceAfter = null,
    AdjustmentCategory? AdjustmentCategory = null,
    string? BaseUnitName = null,
    Guid? SalesInvoiceId = null,
    Guid? SalesReturnId = null);

public sealed record OpeningBalanceBatchSummaryResult(
    Guid Id,
    string BatchNumber,
    string? Notes,
    int LineCount,
    decimal TotalUnits,
    DateTimeOffset PostedAtUtc,
    string PerformedByUserId,
    string? PerformedByUserName);

public sealed record OpeningBalanceBatchDetailResult(
    Guid Id,
    string BatchNumber,
    string? Notes,
    int LineCount,
    decimal TotalUnits,
    DateTimeOffset PostedAtUtc,
    string PerformedByUserId,
    string? PerformedByUserName,
    IReadOnlyList<StockMovementResult> Movements);

public sealed record StocktakeSessionSummaryResult(
    Guid Id,
    string ReferenceNumber,
    StocktakeStatus Status,
    string? Notes,
    int LineCount,
    int CountedLineCount,
    DateTimeOffset StartedAtUtc,
    string StartedByUserId,
    string? StartedByUserName,
    DateTimeOffset? PostedAtUtc,
    string? PostedByUserId,
    string? PostedByUserName,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledByUserId,
    string? CancelledByUserName);

public sealed record StocktakeLineResult(
    Guid Id,
    Guid ProductId,
    string ProductName,
    Guid ProductVariantId,
    string Sku,
    string? Barcode,
    string? Size,
    string? Color,
    bool ProductIsActive,
    bool VariantIsActive,
    decimal SystemQuantitySnapshot,
    decimal? PhysicalQuantity,
    decimal? VarianceQuantity,
    Guid? AdjustmentMovementId,
    string? Notes,
    decimal? TotalValue = null,
    string? BaseUnitName = null);

public sealed record StocktakeProductTotalResult(
    Guid ProductId,
    string ProductName,
    decimal SystemQuantityTotal,
    decimal? PhysicalQuantityTotal,
    decimal? VarianceQuantityTotal,
    int LineCount,
    int CountedLineCount);

public sealed record StocktakeSessionDetailResult(
    Guid Id,
    string ReferenceNumber,
    StocktakeStatus Status,
    string? Notes,
    DateTimeOffset StartedAtUtc,
    string StartedByUserId,
    string? StartedByUserName,
    DateTimeOffset? PostedAtUtc,
    string? PostedByUserId,
    string? PostedByUserName,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledByUserId,
    string? CancelledByUserName,
    IReadOnlyList<StocktakeLineResult> Lines,
    IReadOnlyList<StocktakeProductTotalResult> ProductTotals);

public sealed record StocktakeDriftItem(
    Guid ProductVariantId,
    string Sku,
    decimal CapturedQuantity,
    decimal CurrentQuantity);

public sealed record WarehouseOptionResult(
    Guid Id,
    string Code,
    string Name,
    bool IsActive);

public interface IInventoryStore
{
    Task<InventoryResult<WarehouseOptionResult?>> GetDefaultWarehouseAsync(
        CancellationToken cancellationToken);
    Task<InventoryResult<PagedResult<VariantStockResult>>> SearchBalancesAsync(
        StockBalanceSearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<InventoryResult<ProductStockResult>> GetProductStockAsync(
        Guid productId,
        CancellationToken cancellationToken);

    Task<InventoryResult<VariantStockResult>> GetVariantStockAsync(
        Guid variantId,
        CancellationToken cancellationToken);

    Task<InventoryResult<PagedResult<StockMovementResult>>> SearchMovementsAsync(
        StockMovementSearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>> ListOpeningBalanceBatchesAsync(
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken);

    Task<InventoryResult<OpeningBalanceBatchDetailResult>> GetOpeningBalanceBatchAsync(
        Guid batchId,
        CancellationToken cancellationToken);

    Task<InventoryResult<PagedResult<StocktakeSessionSummaryResult>>> ListStocktakeSessionsAsync(
        StocktakeStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken);

    Task<InventoryResult<StocktakeSessionDetailResult>> GetStocktakeSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken);

    Task<InventoryResult<Guid>> ExecuteManualAdjustmentAsync(
        ManualAdjustmentInput input,
        string performedByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken);

    Task<InventoryResult<Guid>> ExecuteOpeningBalanceBatchAsync(
        CreateOpeningBalanceBatchInput input,
        string performedByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken);

    Task<InventoryResult<Guid>> CreateStocktakeDraftAsync(
        CreateStocktakeInput input,
        string startedByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken);

    Task<InventoryResult> SaveStocktakeCountsAsync(
        SaveStocktakeCountsInput input,
        CancellationToken cancellationToken);

    Task<InventoryResult> RefreshStocktakeSnapshotsAsync(
        Guid sessionId,
        CancellationToken cancellationToken);

    Task<InventoryResult> ExecuteStocktakePostingAsync(
        Guid sessionId,
        string postedByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken);

    Task<InventoryResult> CancelStocktakeAsync(
        Guid sessionId,
        string cancelledByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken);
}

public interface IInventoryUseCases
{
    Task<InventoryResult<WarehouseOptionResult?>> GetDefaultWarehouseAsync(
        CancellationToken cancellationToken = default);
    Task<InventoryResult<PagedResult<VariantStockResult>>> SearchBalancesAsync(
        StockBalanceSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<InventoryResult<ProductStockResult>> GetProductStockAsync(
        Guid productId,
        CancellationToken cancellationToken = default);

    Task<InventoryResult<VariantStockResult>> GetVariantStockAsync(
        Guid variantId,
        CancellationToken cancellationToken = default);

    Task<InventoryResult<PagedResult<StockMovementResult>>> SearchMovementsAsync(
        StockMovementSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>> ListOpeningBalanceBatchesAsync(
        int pageNumber = 1,
        int pageSize = InventoryDefaults.DefaultPageSize,
        CancellationToken cancellationToken = default);

    Task<InventoryResult<OpeningBalanceBatchDetailResult>> GetOpeningBalanceBatchAsync(
        Guid batchId,
        CancellationToken cancellationToken = default);

    Task<InventoryResult<PagedResult<StocktakeSessionSummaryResult>>> ListStocktakeSessionsAsync(
        StocktakeStatus? status = null,
        int pageNumber = 1,
        int pageSize = InventoryDefaults.DefaultPageSize,
        CancellationToken cancellationToken = default);

    Task<InventoryResult<StocktakeSessionDetailResult>> GetStocktakeSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task<InventoryResult<Guid>> PostManualAdjustmentAsync(
        ManualAdjustmentInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<InventoryResult<Guid>> PostOpeningBalanceBatchAsync(
        CreateOpeningBalanceBatchInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<InventoryResult<Guid>> CreateStocktakeDraftAsync(
        CreateStocktakeInput input,
        string startedByUserId,
        CancellationToken cancellationToken = default);

    Task<InventoryResult> SaveStocktakeCountsAsync(
        SaveStocktakeCountsInput input,
        CancellationToken cancellationToken = default);

    Task<InventoryResult> RefreshStocktakeSnapshotsAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task<InventoryResult> PostStocktakeAsync(
        Guid sessionId,
        string postedByUserId,
        CancellationToken cancellationToken = default);

    Task<InventoryResult> CancelStocktakeAsync(
        Guid sessionId,
        string cancelledByUserId,
        CancellationToken cancellationToken = default);
}
