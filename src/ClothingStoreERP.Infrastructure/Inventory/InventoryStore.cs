using System.Data.Common;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Inventory;

internal sealed class InventoryStore : IInventoryStore
{
    private const int AppLockTimeoutMs = 30000;

    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<InventoryStore> _logger;

    public InventoryStore(ApplicationDbContext dbContext, ILogger<InventoryStore> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<InventoryResult<PagedResult<VariantStockResult>>> SearchBalancesAsync(
        StockBalanceSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            if (!warehouseId.HasValue)
            {
                return InventoryResult<PagedResult<VariantStockResult>>.Failure("DefaultWarehouseMissing");
            }

            var activeWarehouseId = warehouseId.Value;
            var hasName = !string.IsNullOrWhiteSpace(criteria.Name);
            var nameFilter = criteria.Name;
            var hasSize = !string.IsNullOrWhiteSpace(criteria.Size);
            var sizeFilter = criteria.Size;
            var hasColor = !string.IsNullOrWhiteSpace(criteria.Color);
            var colorFilter = criteria.Color;
            var hasSku = !string.IsNullOrWhiteSpace(criteria.Sku);
            var skuNormalized = hasSku ? criteria.Sku!.Trim().ToUpperInvariant() : null;
            var hasBarcode = !string.IsNullOrWhiteSpace(criteria.Barcode);
            var barcodeFilter = criteria.Barcode;

            var query =
                from variant in _dbContext.ProductVariants.AsNoTracking()
                join balance in _dbContext.StockBalances.AsNoTracking()
                    .Where(candidate => candidate.WarehouseId == activeWarehouseId)
                    on variant.Id equals balance.ProductVariantId into balances
                from balance in balances.DefaultIfEmpty()
                select new
                {
                    Variant = variant,
                    Product = variant.Product!,
                    ProductId = EF.Property<Guid>(variant, CatalogModelConstants.ProductIdColumn),
                    CategoryId = EF.Property<Guid>(variant.Product!, CatalogModelConstants.CategoryIdProperty),
                    CategoryName = variant.Product!.Category.Name,
                    BrandId = EF.Property<Guid?>(variant.Product!, CatalogModelConstants.BrandIdProperty),
                    BrandName = variant.Product!.Brand != null ? variant.Product.Brand.Name : null,
                    QuantityOnHand = balance != null ? balance.QuantityOnHand : 0m,
                    UpdatedAtUtc = balance != null ? (DateTimeOffset?)balance.UpdatedAtUtc : null
                };

            if (!criteria.IncludeInactive)
            {
                query = query.Where(row => row.Product.IsActive && row.Variant.IsActive);
            }

            if (hasName)
            {
                query = query.Where(row => row.Product.Name.Contains(nameFilter!));
            }

            if (hasSize)
            {
                query = query.Where(row => row.Variant.Size != null && row.Variant.Size.Contains(sizeFilter!));
            }

            if (hasColor)
            {
                query = query.Where(row => row.Variant.Color != null && row.Variant.Color.Contains(colorFilter!));
            }

            if (hasSku)
            {
                query = query.Where(row =>
                    EF.Property<string>(row.Variant, CatalogModelConstants.NormalizedSkuColumn) == skuNormalized);
            }

            if (hasBarcode)
            {
                query = query.Where(row => row.Variant.Barcode != null && row.Variant.Barcode == barcodeFilter);
            }

            if (criteria.CategoryId.HasValue)
            {
                var categoryId = criteria.CategoryId.Value;
                query = query.Where(row => row.CategoryId == categoryId);
            }

            if (criteria.BrandId.HasValue)
            {
                var brandId = criteria.BrandId.Value;
                query = query.Where(row => row.BrandId == brandId);
            }

            if (criteria.StockState == StockFilterState.InStock)
            {
                query = query.Where(row => row.QuantityOnHand > 0m);
            }
            else if (criteria.StockState == StockFilterState.OutOfStock)
            {
                query = query.Where(row => row.QuantityOnHand == 0m);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var items = await query
                .OrderBy(row => row.Product.Name)
                .ThenBy(row => row.Variant.Sku)
                .Skip(skip)
                .Take(criteria.PageSize)
                .Select(row => new VariantStockResult(
                    row.Variant.Id,
                    row.ProductId,
                    row.Product.Name,
                    row.CategoryName,
                    row.BrandName,
                    row.Variant.Sku,
                    row.Variant.Barcode,
                    row.Variant.Size,
                    row.Variant.Color,
                    row.Product.IsActive,
                    row.Variant.IsActive,
                    row.QuantityOnHand,
                    row.UpdatedAtUtc))
                .ToListAsync(cancellationToken);

            return InventoryResult<PagedResult<VariantStockResult>>.Success(
                new PagedResult<VariantStockResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<PagedResult<VariantStockResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchBalances", exception);
            return InventoryResult<PagedResult<VariantStockResult>>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult<ProductStockResult>> GetProductStockAsync(
        Guid productId,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            if (!warehouseId.HasValue)
            {
                return InventoryResult<ProductStockResult>.Failure("DefaultWarehouseMissing");
            }

            var product = await _dbContext.Products
                .AsNoTracking()
                .Where(candidate => candidate.Id == productId)
                .Select(candidate => new
                {
                    candidate.Id,
                    candidate.Name,
                    CategoryName = candidate.Category.Name,
                    BrandName = candidate.Brand != null ? candidate.Brand.Name : null,
                    candidate.IsActive
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (product is null)
            {
                return InventoryResult<ProductStockResult>.NotFound("ProductNotFound");
            }

            var activeWarehouseId = warehouseId.Value;
            var variants = await (
                from variant in _dbContext.ProductVariants.AsNoTracking()
                    .Where(v => EF.Property<Guid>(v, CatalogModelConstants.ProductIdColumn) == productId)
                join balance in _dbContext.StockBalances.AsNoTracking()
                    .Where(b => b.WarehouseId == activeWarehouseId)
                    on variant.Id equals balance.ProductVariantId into balances
                from balance in balances.DefaultIfEmpty()
                orderby variant.Sku
                select new VariantStockResult(
                    variant.Id,
                    product.Id,
                    product.Name,
                    product.CategoryName,
                    product.BrandName,
                    variant.Sku,
                    variant.Barcode,
                    variant.Size,
                    variant.Color,
                    product.IsActive,
                    variant.IsActive,
                    balance != null ? balance.QuantityOnHand : 0m,
                    balance != null ? (DateTimeOffset?)balance.UpdatedAtUtc : null))
                .ToListAsync(cancellationToken);

            var totalQuantity = variants.Sum(v => v.QuantityOnHand);

            return InventoryResult<ProductStockResult>.Success(new ProductStockResult(
                product.Id,
                product.Name,
                product.CategoryName,
                product.BrandName,
                product.IsActive,
                totalQuantity,
                variants));
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<ProductStockResult>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetProductStock", exception);
            return InventoryResult<ProductStockResult>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult<VariantStockResult>> GetVariantStockAsync(
        Guid variantId,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            if (!warehouseId.HasValue)
            {
                return InventoryResult<VariantStockResult>.Failure("DefaultWarehouseMissing");
            }

            var activeWarehouseId = warehouseId.Value;
            var result = await (
                from variant in _dbContext.ProductVariants.AsNoTracking()
                    .Where(v => v.Id == variantId)
                join balance in _dbContext.StockBalances.AsNoTracking()
                    .Where(b => b.WarehouseId == activeWarehouseId)
                    on variant.Id equals balance.ProductVariantId into balances
                from balance in balances.DefaultIfEmpty()
                select new VariantStockResult(
                    variant.Id,
                    EF.Property<Guid>(variant, CatalogModelConstants.ProductIdColumn),
                    variant.Product!.Name,
                    variant.Product.Category.Name,
                    variant.Product.Brand != null ? variant.Product.Brand.Name : null,
                    variant.Sku,
                    variant.Barcode,
                    variant.Size,
                    variant.Color,
                    variant.Product.IsActive,
                    variant.IsActive,
                    balance != null ? balance.QuantityOnHand : 0m,
                    balance != null ? (DateTimeOffset?)balance.UpdatedAtUtc : null))
                .SingleOrDefaultAsync(cancellationToken);

            return result is null
                ? InventoryResult<VariantStockResult>.NotFound("VariantNotFound")
                : InventoryResult<VariantStockResult>.Success(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<VariantStockResult>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetVariantStock", exception);
            return InventoryResult<VariantStockResult>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult<PagedResult<StockMovementResult>>> SearchMovementsAsync(
        StockMovementSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            if (!warehouseId.HasValue)
            {
                return InventoryResult<PagedResult<StockMovementResult>>.Failure("DefaultWarehouseMissing");
            }

            var activeWarehouseId = warehouseId.Value;
            var hasSku = !string.IsNullOrWhiteSpace(criteria.Sku);
            var skuNormalized = hasSku ? criteria.Sku!.Trim().ToUpperInvariant() : null;
            var hasBarcode = !string.IsNullOrWhiteSpace(criteria.Barcode);
            var barcodeFilter = criteria.Barcode;
            var hasUser = !string.IsNullOrWhiteSpace(criteria.PerformedByUserId);
            var userFilter = criteria.PerformedByUserId;

            var query =
                from movement in _dbContext.StockMovements.AsNoTracking()
                    .Where(m => m.WarehouseId == activeWarehouseId)
                join product in _dbContext.Products.AsNoTracking()
                    on movement.ProductId equals product.Id
                join variant in _dbContext.ProductVariants.AsNoTracking()
                    on movement.ProductVariantId equals variant.Id
                join user in _dbContext.Users.AsNoTracking()
                    on movement.PerformedByUserId equals user.Id into users
                from user in users.DefaultIfEmpty()
                select new
                {
                    Movement = movement,
                    ProductName = product.Name,
                    Variant = variant,
                    UserName = user != null ? user.UserName : null
                };

            if (criteria.ProductId.HasValue)
            {
                var productId = criteria.ProductId.Value;
                query = query.Where(row => row.Movement.ProductId == productId);
            }

            if (criteria.ProductVariantId.HasValue)
            {
                var variantId = criteria.ProductVariantId.Value;
                query = query.Where(row => row.Movement.ProductVariantId == variantId);
            }

            if (hasSku)
            {
                query = query.Where(row =>
                    row.Movement.SkuSnapshot.ToUpper() == skuNormalized
                    || EF.Property<string>(row.Variant, CatalogModelConstants.NormalizedSkuColumn) == skuNormalized);
            }

            if (hasBarcode)
            {
                query = query.Where(row => row.Variant.Barcode != null && row.Variant.Barcode == barcodeFilter);
            }

            if (criteria.MovementType.HasValue)
            {
                var type = criteria.MovementType.Value;
                query = query.Where(row => row.Movement.MovementType == type);
            }

            if (criteria.Direction.HasValue)
            {
                var direction = criteria.Direction.Value;
                query = query.Where(row => row.Movement.Direction == direction);
            }

            if (criteria.SourceType.HasValue)
            {
                var source = criteria.SourceType.Value;
                query = query.Where(row => row.Movement.SourceType == source);
            }

            if (criteria.OpeningBalanceBatchId.HasValue)
            {
                var batchId = criteria.OpeningBalanceBatchId.Value;
                query = query.Where(row => row.Movement.OpeningBalanceBatchId == batchId);
            }

            if (criteria.StocktakeSessionId.HasValue)
            {
                var sessionId = criteria.StocktakeSessionId.Value;
                query = query.Where(row => row.Movement.StocktakeSessionId == sessionId);
            }

            if (criteria.FromUtc.HasValue)
            {
                var fromUtc = criteria.FromUtc.Value;
                query = query.Where(row => row.Movement.OccurredAtUtc >= fromUtc);
            }

            if (criteria.ToUtc.HasValue)
            {
                var toUtc = criteria.ToUtc.Value;
                query = query.Where(row => row.Movement.OccurredAtUtc <= toUtc);
            }

            if (hasUser)
            {
                query = query.Where(row => row.Movement.PerformedByUserId == userFilter);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var items = await query
                .OrderByDescending(row => row.Movement.OccurredAtUtc)
                .ThenBy(row => row.Movement.Id)
                .Skip(skip)
                .Take(criteria.PageSize)
                .Select(row => new StockMovementResult(
                    row.Movement.Id,
                    row.Movement.WarehouseId,
                    row.Movement.ProductId,
                    row.ProductName,
                    row.Movement.ProductVariantId,
                    row.Movement.SkuSnapshot,
                    row.Variant.Sku,
                    row.Movement.MovementType,
                    row.Movement.Direction,
                    row.Movement.Quantity,
                    row.Movement.Direction == StockMovementDirection.Increase
                        ? row.Movement.Quantity
                        : -row.Movement.Quantity,
                    row.Movement.BalanceAfter,
                    row.Movement.SourceType,
                    row.Movement.Reason,
                    row.Movement.Notes,
                    row.Movement.OpeningBalanceBatchId,
                    row.Movement.StocktakeSessionId,
                    row.Movement.OccurredAtUtc,
                    row.Movement.PerformedByUserId,
                    row.UserName,
                    row.Movement.PurchaseInvoiceId,
                    row.Movement.PurchaseReturnId))
                .ToListAsync(cancellationToken);

            return InventoryResult<PagedResult<StockMovementResult>>.Success(
                new PagedResult<StockMovementResult>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<PagedResult<StockMovementResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchMovements", exception);
            return InventoryResult<PagedResult<StockMovementResult>>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>> ListOpeningBalanceBatchesAsync(
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            if (!warehouseId.HasValue)
            {
                return InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>.Failure("DefaultWarehouseMissing");
            }

            var activeWarehouseId = warehouseId.Value;
            var query =
                from batch in _dbContext.OpeningBalanceBatches.AsNoTracking()
                    .Where(b => b.WarehouseId == activeWarehouseId)
                join user in _dbContext.Users.AsNoTracking()
                    on batch.PerformedByUserId equals user.Id into users
                from user in users.DefaultIfEmpty()
                select new
                {
                    Batch = batch,
                    UserName = user != null ? user.UserName : null,
                    LineCount = batch.Movements.Count,
                    TotalUnits = batch.Movements.Sum(m => (decimal?)m.Quantity) ?? 0m
                };

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (pageNumber - 1) * pageSize;

            var items = await query
                .OrderByDescending(row => row.Batch.PostedAtUtc)
                .ThenBy(row => row.Batch.Id)
                .Skip(skip)
                .Take(pageSize)
                .Select(row => new OpeningBalanceBatchSummaryResult(
                    row.Batch.Id,
                    row.Batch.BatchNumber,
                    row.Batch.Notes,
                    row.LineCount,
                    row.TotalUnits,
                    row.Batch.PostedAtUtc,
                    row.Batch.PerformedByUserId,
                    row.UserName))
                .ToListAsync(cancellationToken);

            return InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>.Success(
                new PagedResult<OpeningBalanceBatchSummaryResult>(items, pageNumber, pageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("ListOpeningBalanceBatches", exception);
            return InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult<OpeningBalanceBatchDetailResult>> GetOpeningBalanceBatchAsync(
        Guid batchId,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            if (!warehouseId.HasValue)
            {
                return InventoryResult<OpeningBalanceBatchDetailResult>.Failure("DefaultWarehouseMissing");
            }

            var activeWarehouseId = warehouseId.Value;
            var batch = await (
                from candidate in _dbContext.OpeningBalanceBatches.AsNoTracking()
                    .Where(b => b.Id == batchId && b.WarehouseId == activeWarehouseId)
                join user in _dbContext.Users.AsNoTracking()
                    on candidate.PerformedByUserId equals user.Id into users
                from user in users.DefaultIfEmpty()
                select new
                {
                    candidate.Id,
                    candidate.BatchNumber,
                    candidate.Notes,
                    candidate.PostedAtUtc,
                    candidate.PerformedByUserId,
                    UserName = user != null ? user.UserName : null
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (batch is null)
            {
                return InventoryResult<OpeningBalanceBatchDetailResult>.NotFound("OpeningBalanceBatchNotFound");
            }

            var movements = await (
                from movement in _dbContext.StockMovements.AsNoTracking()
                    .Where(m => m.OpeningBalanceBatchId == batch.Id)
                join product in _dbContext.Products.AsNoTracking()
                    on movement.ProductId equals product.Id
                join variant in _dbContext.ProductVariants.AsNoTracking()
                    on movement.ProductVariantId equals variant.Id
                join user in _dbContext.Users.AsNoTracking()
                    on movement.PerformedByUserId equals user.Id into users
                from user in users.DefaultIfEmpty()
                orderby movement.SkuSnapshot
                select new StockMovementResult(
                    movement.Id,
                    movement.WarehouseId,
                    movement.ProductId,
                    product.Name,
                    movement.ProductVariantId,
                    movement.SkuSnapshot,
                    variant.Sku,
                    movement.MovementType,
                    movement.Direction,
                    movement.Quantity,
                    movement.Quantity,
                    movement.BalanceAfter,
                    movement.SourceType,
                    movement.Reason,
                    movement.Notes,
                    movement.OpeningBalanceBatchId,
                    movement.StocktakeSessionId,
                    movement.OccurredAtUtc,
                    movement.PerformedByUserId,
                    user != null ? user.UserName : null))
                .ToListAsync(cancellationToken);

            return InventoryResult<OpeningBalanceBatchDetailResult>.Success(
                new OpeningBalanceBatchDetailResult(
                    batch.Id,
                    batch.BatchNumber,
                    batch.Notes,
                    movements.Count,
                    movements.Sum(m => m.Quantity),
                    batch.PostedAtUtc,
                    batch.PerformedByUserId,
                    batch.UserName,
                    movements));
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<OpeningBalanceBatchDetailResult>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetOpeningBalanceBatch", exception);
            return InventoryResult<OpeningBalanceBatchDetailResult>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult<PagedResult<StocktakeSessionSummaryResult>>> ListStocktakeSessionsAsync(
        StocktakeStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            if (!warehouseId.HasValue)
            {
                return InventoryResult<PagedResult<StocktakeSessionSummaryResult>>.Failure("DefaultWarehouseMissing");
            }

            var activeWarehouseId = warehouseId.Value;
            var sessionsQuery = _dbContext.StocktakeSessions
                .AsNoTracking()
                .Where(s => s.WarehouseId == activeWarehouseId);

            if (status.HasValue)
            {
                var filterStatus = status.Value;
                sessionsQuery = sessionsQuery.Where(s => s.Status == filterStatus);
            }

            var totalCount = await sessionsQuery.CountAsync(cancellationToken);
            var skip = (pageNumber - 1) * pageSize;

            var pageSessions = await sessionsQuery
                .OrderByDescending(s => s.StartedAtUtc)
                .ThenBy(s => s.Id)
                .Skip(skip)
                .Take(pageSize)
                .Select(s => new
                {
                    s.Id,
                    s.ReferenceNumber,
                    s.Status,
                    s.Notes,
                    LineCount = s.Lines.Count,
                    CountedLineCount = s.Lines.Count(l => l.PhysicalQuantity != null),
                    s.StartedAtUtc,
                    s.StartedByUserId,
                    s.PostedAtUtc,
                    s.PostedByUserId,
                    s.CancelledAtUtc,
                    s.CancelledByUserId
                })
                .ToListAsync(cancellationToken);

            var userIds = pageSessions
                .SelectMany(s => new[] { s.StartedByUserId, s.PostedByUserId, s.CancelledByUserId })
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            var userNames = await LoadUserNamesAsync(userIds, cancellationToken);

            var items = pageSessions
                .Select(s => new StocktakeSessionSummaryResult(
                    s.Id,
                    s.ReferenceNumber,
                    s.Status,
                    s.Notes,
                    s.LineCount,
                    s.CountedLineCount,
                    s.StartedAtUtc,
                    s.StartedByUserId,
                    GetUserName(userNames, s.StartedByUserId),
                    s.PostedAtUtc,
                    s.PostedByUserId,
                    GetUserName(userNames, s.PostedByUserId),
                    s.CancelledAtUtc,
                    s.CancelledByUserId,
                    GetUserName(userNames, s.CancelledByUserId)))
                .ToList();

            return InventoryResult<PagedResult<StocktakeSessionSummaryResult>>.Success(
                new PagedResult<StocktakeSessionSummaryResult>(items, pageNumber, pageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<PagedResult<StocktakeSessionSummaryResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("ListStocktakeSessions", exception);
            return InventoryResult<PagedResult<StocktakeSessionSummaryResult>>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult<StocktakeSessionDetailResult>> GetStocktakeSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            if (!warehouseId.HasValue)
            {
                return InventoryResult<StocktakeSessionDetailResult>.Failure("DefaultWarehouseMissing");
            }

            var activeWarehouseId = warehouseId.Value;
            var session = await _dbContext.StocktakeSessions
                .AsNoTracking()
                .Where(s => s.Id == sessionId && s.WarehouseId == activeWarehouseId)
                .Select(s => new
                {
                    s.Id,
                    s.ReferenceNumber,
                    s.Status,
                    s.Notes,
                    s.StartedAtUtc,
                    s.StartedByUserId,
                    s.PostedAtUtc,
                    s.PostedByUserId,
                    s.CancelledAtUtc,
                    s.CancelledByUserId
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (session is null)
            {
                return InventoryResult<StocktakeSessionDetailResult>.NotFound("StocktakeNotFound");
            }

            var lines = await (
                from line in _dbContext.StocktakeLines.AsNoTracking()
                    .Where(l => l.StocktakeSessionId == session.Id)
                join product in _dbContext.Products.AsNoTracking()
                    on line.ProductId equals product.Id
                join variant in _dbContext.ProductVariants.AsNoTracking()
                    on line.ProductVariantId equals variant.Id
                orderby product.Name, variant.Sku
                select new StocktakeLineResult(
                    line.Id,
                    line.ProductId,
                    product.Name,
                    line.ProductVariantId,
                    variant.Sku,
                    variant.Barcode,
                    variant.Size,
                    variant.Color,
                    product.IsActive,
                    variant.IsActive,
                    line.SystemQuantitySnapshot,
                    line.PhysicalQuantity,
                    line.PhysicalQuantity.HasValue
                        ? line.PhysicalQuantity.Value - line.SystemQuantitySnapshot
                        : null,
                    line.AdjustmentMovementId,
                    line.Notes))
                .ToListAsync(cancellationToken);

            var productTotals = lines
                .GroupBy(l => new { l.ProductId, l.ProductName })
                .OrderBy(g => g.Key.ProductName)
                .Select(g =>
                {
                    var allCounted = g.All(l => l.PhysicalQuantity.HasValue);
                    var systemTotal = g.Sum(l => l.SystemQuantitySnapshot);
                    decimal? physicalTotal = allCounted ? g.Sum(l => l.PhysicalQuantity!.Value) : null;
                    decimal? varianceTotal = allCounted ? physicalTotal!.Value - systemTotal : null;
                    return new StocktakeProductTotalResult(
                        g.Key.ProductId,
                        g.Key.ProductName,
                        systemTotal,
                        physicalTotal,
                        varianceTotal,
                        g.Count(),
                        g.Count(l => l.PhysicalQuantity.HasValue));
                })
                .ToList();

            var userIds = new[] { session.StartedByUserId, session.PostedByUserId, session.CancelledByUserId }
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            var userNames = await LoadUserNamesAsync(userIds, cancellationToken);

            return InventoryResult<StocktakeSessionDetailResult>.Success(
                new StocktakeSessionDetailResult(
                    session.Id,
                    session.ReferenceNumber,
                    session.Status,
                    session.Notes,
                    session.StartedAtUtc,
                    session.StartedByUserId,
                    GetUserName(userNames, session.StartedByUserId),
                    session.PostedAtUtc,
                    session.PostedByUserId,
                    GetUserName(userNames, session.PostedByUserId),
                    session.CancelledAtUtc,
                    session.CancelledByUserId,
                    GetUserName(userNames, session.CancelledByUserId),
                    lines,
                    productTotals));
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<StocktakeSessionDetailResult>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetStocktakeSession", exception);
            return InventoryResult<StocktakeSessionDetailResult>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult<Guid>> ExecuteManualAdjustmentAsync(
        ManualAdjustmentInput input,
        string performedByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var transaction = await TryBeginTransactionAsync("ExecuteManualAdjustment", cancellationToken);
        if (transaction is null)
        {
            return InventoryResult<Guid>.Failure("InventoryPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult<Guid>.Failure("DefaultWarehouseMissing");
                }

                var lockResult = await AcquireVariantLocksAsync(
                    transaction,
                    warehouseId.Value,
                    [input.ProductVariantId],
                    cancellationToken);
                if (lockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return MapNonSuccessResult<Guid>(lockResult);
                }

                var variant = await LoadVariantMetadataAsync(input.ProductVariantId, cancellationToken);
                if (variant is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult<Guid>.NotFound("VariantNotFound", nameof(input.ProductVariantId));
                }

                if (input.ProductId.HasValue && input.ProductId.Value != variant.ProductId)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult<Guid>.Validation(new InventoryError(
                        "ProductVariantMismatch",
                        nameof(input.ProductId),
                        "The specified Product does not match the selected SKU."));
                }

                var balance = await _dbContext.StockBalances
                    .SingleOrDefaultAsync(
                        b => b.WarehouseId == warehouseId.Value && b.ProductVariantId == variant.VariantId,
                        cancellationToken);

                var isNewBalance = balance is null;
                balance ??= StockBalance.Create(
                    warehouseId.Value,
                    variant.ProductId,
                    variant.VariantId,
                    operationTimestampUtc);

                decimal balanceAfter;
                try
                {
                    balanceAfter = balance.ApplyMovement(input.Direction, input.Quantity, operationTimestampUtc);
                }
                catch (InsufficientStockException insufficient)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult<Guid>.InsufficientStock(
                        variant.Sku,
                        insufficient.RequestedQuantity,
                        insufficient.AvailableQuantity,
                        nameof(input.Quantity));
                }
                catch (Exception exception) when (exception is ArgumentException or ArgumentOutOfRangeException)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult<Guid>.Validation(new InventoryError("QuantityOutOfRange", nameof(input.Quantity), exception.Message));
                }

                var movement = StockMovement.CreateManualAdjustment(
                    warehouseId.Value,
                    variant.ProductId,
                    variant.VariantId,
                    variant.Sku,
                    input.Direction,
                    input.Quantity,
                    balanceAfter,
                    input.Reason,
                    operationTimestampUtc,
                    performedByUserId,
                    input.Notes);

                if (isNewBalance)
                {
                    _dbContext.StockBalances.Add(balance);
                }

                _dbContext.StockMovements.Add(movement);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return InventoryResult<Guid>.Success(movement.Id);
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return InventoryResult<Guid>.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return InventoryResult<Guid>.Conflict("ConcurrencyConflict", null, "The stock balance changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapNonSuccessResult<Guid>(MapDbUpdateException("ExecuteManualAdjustment", exception));
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("ExecuteManualAdjustment", exception);
                return InventoryResult<Guid>.Failure("InventoryPersistenceFailure");
            }
        }
    }

    public async Task<InventoryResult<Guid>> ExecuteOpeningBalanceBatchAsync(
        CreateOpeningBalanceBatchInput input,
        string performedByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var transaction = await TryBeginTransactionAsync("ExecuteOpeningBalanceBatch", cancellationToken);
        if (transaction is null)
        {
            return InventoryResult<Guid>.Failure("InventoryPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult<Guid>.Failure("DefaultWarehouseMissing");
                }

                var variantIds = input.Lines.Select(line => line.ProductVariantId).ToList();
                var lockResult = await AcquireVariantLocksAsync(
                    transaction,
                    warehouseId.Value,
                    variantIds,
                    cancellationToken);
                if (lockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return MapNonSuccessResult<Guid>(lockResult);
                }

                var variantsById = await LoadVariantsMetadataAsync(variantIds, cancellationToken);
                var validationErrors = new List<InventoryError>();

                for (var index = 0; index < input.Lines.Count; index++)
                {
                    var line = input.Lines[index];
                    if (!variantsById.TryGetValue(line.ProductVariantId, out var variant))
                    {
                        validationErrors.Add(new InventoryError(
                            "VariantNotFound",
                            $"Lines[{index}].ProductVariantId",
                            "The selected SKU was not found."));
                        continue;
                    }

                    if (line.ProductId.HasValue && line.ProductId.Value != variant.ProductId)
                    {
                        validationErrors.Add(new InventoryError(
                            "ProductVariantMismatch",
                            $"Lines[{index}].ProductId",
                            "The specified Product does not match the selected SKU.",
                            variant.Sku));
                    }

                    if (!variant.ProductIsActive || !variant.VariantIsActive)
                    {
                        validationErrors.Add(new InventoryError(
                            "InactiveSkuNotAllowedForOpeningBalance",
                            $"Lines[{index}].ProductVariantId",
                            $"Opening Balance is not allowed for inactive SKU '{variant.Sku}'.",
                            variant.Sku));
                    }
                }

                if (validationErrors.Count > 0)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult<Guid>.Validation(validationErrors.ToArray());
                }

                var existingOpeningVariantIds = await _dbContext.StockMovements
                    .AsNoTracking()
                    .Where(m =>
                        m.WarehouseId == warehouseId.Value
                        && m.MovementType == StockMovementType.OpeningBalance
                        && variantIds.Contains(m.ProductVariantId))
                    .Select(m => m.ProductVariantId)
                    .ToListAsync(cancellationToken);

                if (existingOpeningVariantIds.Count > 0)
                {
                    await RollbackSafelyAsync(transaction);
                    var conflicts = existingOpeningVariantIds
                        .Select(id => new InventoryError(
                            "OpeningBalanceExists",
                            null,
                            $"An Opening Balance already exists for SKU '{variantsById[id].Sku}'.",
                            variantsById[id].Sku))
                        .ToArray();
                    return new InventoryResult<Guid>(InventoryOutcome.Conflict, default, conflicts);
                }

                var existingBalances = await _dbContext.StockBalances
                    .Where(b => b.WarehouseId == warehouseId.Value && variantIds.Contains(b.ProductVariantId))
                    .ToDictionaryAsync(b => b.ProductVariantId, cancellationToken);

                var batchId = Guid.NewGuid();
                var batchNumber = $"OB-{operationTimestampUtc:yyyyMMdd}-{batchId.ToString("N")[..8].ToUpperInvariant()}";
                var movements = new List<StockMovement>(input.Lines.Count);

                foreach (var line in input.Lines)
                {
                    var variant = variantsById[line.ProductVariantId];
                    if (!existingBalances.TryGetValue(variant.VariantId, out var balance))
                    {
                        balance = StockBalance.Create(
                            warehouseId.Value,
                            variant.ProductId,
                            variant.VariantId,
                            operationTimestampUtc);
                        _dbContext.StockBalances.Add(balance);
                        existingBalances[variant.VariantId] = balance;
                    }

                    var balanceAfter = balance.ApplyMovement(
                        StockMovementDirection.Increase,
                        line.Quantity,
                        operationTimestampUtc);

                    movements.Add(StockMovement.CreateOpeningBalance(
                        warehouseId.Value,
                        variant.ProductId,
                        variant.VariantId,
                        variant.Sku,
                        line.Quantity,
                        balanceAfter,
                        batchId,
                        operationTimestampUtc,
                        performedByUserId,
                        notes: input.Notes));
                }

                var batch = OpeningBalanceBatch.Create(
                    batchId,
                    warehouseId.Value,
                    batchNumber,
                    operationTimestampUtc,
                    performedByUserId,
                    movements,
                    input.Notes);

                _dbContext.OpeningBalanceBatches.Add(batch);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return InventoryResult<Guid>.Success(batch.Id);
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return InventoryResult<Guid>.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return InventoryResult<Guid>.Conflict("ConcurrencyConflict", null, "A stock balance changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapNonSuccessResult<Guid>(MapDbUpdateException("ExecuteOpeningBalanceBatch", exception));
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("ExecuteOpeningBalanceBatch", exception);
                return InventoryResult<Guid>.Failure("InventoryPersistenceFailure");
            }
        }
    }

    public async Task<InventoryResult<Guid>> CreateStocktakeDraftAsync(
        CreateStocktakeInput input,
        string startedByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var transaction = await TryBeginTransactionAsync("CreateStocktakeDraft", cancellationToken);
        if (transaction is null)
        {
            return InventoryResult<Guid>.Failure("InventoryPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult<Guid>.Failure("DefaultWarehouseMissing");
                }

                var variantsQuery = _dbContext.ProductVariants.AsNoTracking();
                if (input.ScopeType == StocktakeScopeType.AllActive)
                {
                    variantsQuery = variantsQuery.Where(v => v.IsActive && v.Product!.IsActive);
                }
                else
                {
                    var productIds = input.ProductIds?.Where(id => id != Guid.Empty).Distinct().ToList() ?? [];
                    var categoryIds = input.CategoryIds?.Where(id => id != Guid.Empty).Distinct().ToList() ?? [];
                    var brandIds = input.BrandIds?.Where(id => id != Guid.Empty).Distinct().ToList() ?? [];
                    var variantIdsFilter = input.ProductVariantIds?.Where(id => id != Guid.Empty).Distinct().ToList() ?? [];

                    variantsQuery = variantsQuery.Where(v =>
                        (variantIdsFilter.Count > 0 && variantIdsFilter.Contains(v.Id))
                        || (productIds.Count > 0 && productIds.Contains(EF.Property<Guid>(v, CatalogModelConstants.ProductIdColumn)))
                        || (categoryIds.Count > 0 && categoryIds.Contains(EF.Property<Guid>(v.Product!, CatalogModelConstants.CategoryIdProperty)))
                        || (brandIds.Count > 0
                            && EF.Property<Guid?>(v.Product!, CatalogModelConstants.BrandIdProperty) != null
                            && brandIds.Contains(EF.Property<Guid?>(v.Product!, CatalogModelConstants.BrandIdProperty)!.Value)));
                }

                var selectedVariants = await variantsQuery
                    .Select(v => new VariantMetadata(
                        v.Id,
                        EF.Property<Guid>(v, CatalogModelConstants.ProductIdColumn),
                        v.Sku,
                        v.Product!.IsActive,
                        v.IsActive))
                    .ToListAsync(cancellationToken);

                if (selectedVariants.Count == 0)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult<Guid>.Validation(new InventoryError(
                        "AtLeastOneLine",
                        nameof(input.ScopeType),
                        "No SKUs matched the selected stocktake scope."));
                }

                var variantIds = selectedVariants.Select(v => v.VariantId).ToList();
                var lockResult = await AcquireVariantLocksAsync(
                    transaction,
                    warehouseId.Value,
                    variantIds,
                    cancellationToken);
                if (lockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return MapNonSuccessResult<Guid>(lockResult);
                }

                var balancesByVariant = await _dbContext.StockBalances
                    .AsNoTracking()
                    .Where(b => b.WarehouseId == warehouseId.Value && variantIds.Contains(b.ProductVariantId))
                    .ToDictionaryAsync(b => b.ProductVariantId, b => b.QuantityOnHand, cancellationToken);

                var sessionId = Guid.NewGuid();
                var referenceNumber = $"ST-{operationTimestampUtc:yyyyMMdd}-{sessionId.ToString("N")[..8].ToUpperInvariant()}";

                var lines = selectedVariants
                    .OrderBy(v => v.Sku)
                    .Select(v => StocktakeLine.Create(
                        sessionId,
                        v.ProductId,
                        v.VariantId,
                        balancesByVariant.GetValueOrDefault(v.VariantId, 0m)))
                    .ToList();

                var session = StocktakeSession.CreateDraft(
                    sessionId,
                    warehouseId.Value,
                    referenceNumber,
                    operationTimestampUtc,
                    startedByUserId,
                    lines,
                    input.Notes);

                _dbContext.StocktakeSessions.Add(session);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return InventoryResult<Guid>.Success(session.Id);
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return InventoryResult<Guid>.Cancelled();
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapNonSuccessResult<Guid>(MapDbUpdateException("CreateStocktakeDraft", exception));
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("CreateStocktakeDraft", exception);
                return InventoryResult<Guid>.Failure("InventoryPersistenceFailure");
            }
        }
    }

    public async Task<InventoryResult> SaveStocktakeCountsAsync(
        SaveStocktakeCountsInput input,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var transaction = await TryBeginTransactionAsync("SaveStocktakeCounts", cancellationToken);
        if (transaction is null)
        {
            return InventoryResult.Failure("InventoryPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Failure("DefaultWarehouseMissing");
                }

                var session = await _dbContext.StocktakeSessions
                    .Include(s => s.Lines)
                    .SingleOrDefaultAsync(s => s.Id == input.SessionId && s.WarehouseId == warehouseId.Value, cancellationToken);

                if (session is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.NotFound("StocktakeNotFound");
                }

                if (session.Status != StocktakeStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Conflict("StocktakeNotDraft", null, "Only Draft stocktake sessions can be updated.");
                }

                var variantIds = input.Lines.Select(l => l.ProductVariantId).ToList();
                var lockResult = await AcquireVariantLocksAsync(
                    transaction,
                    warehouseId.Value,
                    variantIds,
                    cancellationToken);
                if (lockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return lockResult;
                }

                var sessionVariantIds = session.Lines.Select(l => l.ProductVariantId).ToHashSet();
                var unknown = variantIds.FirstOrDefault(id => !sessionVariantIds.Contains(id));
                if (unknown != Guid.Empty)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Validation(new InventoryError(
                        "VariantNotFound",
                        nameof(input.Lines),
                        "One or more SKUs do not belong to this stocktake session."));
                }

                var balancesByVariant = await _dbContext.StockBalances
                    .AsNoTracking()
                    .Where(b => b.WarehouseId == warehouseId.Value && variantIds.Contains(b.ProductVariantId))
                    .ToDictionaryAsync(b => b.ProductVariantId, b => b.QuantityOnHand, cancellationToken);

                foreach (var lineInput in input.Lines)
                {
                    var currentSystemQty = balancesByVariant.GetValueOrDefault(lineInput.ProductVariantId, 0m);
                    session.RecordLineCount(
                        lineInput.ProductVariantId,
                        currentSystemQty,
                        lineInput.PhysicalQuantity,
                        lineInput.Notes);
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return InventoryResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return InventoryResult.Cancelled();
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("SaveStocktakeCounts", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("SaveStocktakeCounts", exception);
                return InventoryResult.Failure("InventoryPersistenceFailure");
            }
        }
    }

    public async Task<InventoryResult> RefreshStocktakeSnapshotsAsync(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("RefreshStocktakeSnapshots", cancellationToken);
        if (transaction is null)
        {
            return InventoryResult.Failure("InventoryPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Failure("DefaultWarehouseMissing");
                }

                var session = await _dbContext.StocktakeSessions
                    .Include(s => s.Lines)
                    .SingleOrDefaultAsync(s => s.Id == sessionId && s.WarehouseId == warehouseId.Value, cancellationToken);

                if (session is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.NotFound("StocktakeNotFound");
                }

                if (session.Status != StocktakeStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Conflict("StocktakeNotDraft", null, "Only Draft stocktake sessions can be refreshed.");
                }

                var variantIds = session.Lines.Select(l => l.ProductVariantId).ToList();
                var lockResult = await AcquireVariantLocksAsync(
                    transaction,
                    warehouseId.Value,
                    variantIds,
                    cancellationToken);
                if (lockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return lockResult;
                }

                var existingBalances = await _dbContext.StockBalances
                    .AsNoTracking()
                    .Where(b => b.WarehouseId == warehouseId.Value && variantIds.Contains(b.ProductVariantId))
                    .ToDictionaryAsync(b => b.ProductVariantId, b => b.QuantityOnHand, cancellationToken);

                var currentBalances = variantIds.ToDictionary(
                    id => id,
                    id => existingBalances.GetValueOrDefault(id, 0m));

                session.RefreshSystemSnapshots(currentBalances);

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return InventoryResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return InventoryResult.Cancelled();
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("RefreshStocktakeSnapshots", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("RefreshStocktakeSnapshots", exception);
                return InventoryResult.Failure("InventoryPersistenceFailure");
            }
        }
    }

    public async Task<InventoryResult> ExecuteStocktakePostingAsync(
        Guid sessionId,
        string postedByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync("ExecuteStocktakePosting", cancellationToken);
        if (transaction is null)
        {
            return InventoryResult.Failure("InventoryPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Failure("DefaultWarehouseMissing");
                }

                var session = await _dbContext.StocktakeSessions
                    .Include(s => s.Lines)
                    .SingleOrDefaultAsync(s => s.Id == sessionId && s.WarehouseId == warehouseId.Value, cancellationToken);

                if (session is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.NotFound("StocktakeNotFound");
                }

                if (session.Status != StocktakeStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Conflict("StocktakeNotDraft", null, "Only Draft stocktake sessions can be posted.");
                }

                if (session.Lines.Any(line => !line.PhysicalQuantity.HasValue))
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Validation(new InventoryError(
                        "PhysicalQuantityRequiredForPost",
                        null,
                        "All stocktake lines must have a physical count before posting."));
                }

                var variantIds = session.Lines.Select(l => l.ProductVariantId).ToList();
                var lockResult = await AcquireVariantLocksAsync(
                    transaction,
                    warehouseId.Value,
                    variantIds,
                    cancellationToken);
                if (lockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return lockResult;
                }

                var variantsById = await LoadVariantsMetadataAsync(variantIds, cancellationToken);
                var existingBalances = await _dbContext.StockBalances
                    .Where(b => b.WarehouseId == warehouseId.Value && variantIds.Contains(b.ProductVariantId))
                    .ToDictionaryAsync(b => b.ProductVariantId, cancellationToken);

                // Pre-posting drift validation against every line (including zero-variance lines).
                var driftErrors = new List<InventoryError>();
                foreach (var line in session.Lines)
                {
                    var liveQuantity = existingBalances.TryGetValue(line.ProductVariantId, out var bal)
                        ? bal.QuantityOnHand
                        : 0m;

                    if (liveQuantity != line.SystemQuantitySnapshot)
                    {
                        var sku = variantsById.TryGetValue(line.ProductVariantId, out var meta)
                            ? meta.Sku
                            : line.ProductVariantId.ToString();

                        driftErrors.Add(new InventoryError(
                            "StocktakeBalanceDrifted",
                            null,
                            $"System balance for SKU '{sku}' changed from {line.SystemQuantitySnapshot} to {liveQuantity}. Review and recount before posting.",
                            sku,
                            RequestedQuantity: null,
                            AvailableQuantity: liveQuantity,
                            CapturedQuantity: line.SystemQuantitySnapshot));
                    }
                }

                if (driftErrors.Count > 0)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return new InventoryResult(InventoryOutcome.Conflict, driftErrors);
                }

                var movementIdsByVariant = new Dictionary<Guid, Guid>();
                foreach (var line in session.Lines)
                {
                    var variance = line.VarianceQuantity!.Value;
                    if (variance == 0m)
                    {
                        continue;
                    }

                    var variant = variantsById[line.ProductVariantId];
                    var direction = variance > 0m ? StockMovementDirection.Increase : StockMovementDirection.Decrease;
                    var delta = Math.Abs(variance);

                    if (!existingBalances.TryGetValue(variant.VariantId, out var balance))
                    {
                        balance = StockBalance.Create(
                            warehouseId.Value,
                            variant.ProductId,
                            variant.VariantId,
                            operationTimestampUtc);
                        _dbContext.StockBalances.Add(balance);
                        existingBalances[variant.VariantId] = balance;
                    }

                    decimal balanceAfter;
                    try
                    {
                        balanceAfter = balance.ApplyMovement(direction, delta, operationTimestampUtc);
                    }
                    catch (InsufficientStockException insufficient)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return InventoryResult.InsufficientStock(
                            variant.Sku,
                            insufficient.RequestedQuantity,
                            insufficient.AvailableQuantity);
                    }

                    var movement = StockMovement.CreateStocktakeVariance(
                        warehouseId.Value,
                        variant.ProductId,
                        variant.VariantId,
                        variant.Sku,
                        direction,
                        delta,
                        balanceAfter,
                        session.Id,
                        operationTimestampUtc,
                        postedByUserId,
                        notes: line.Notes ?? session.Notes);

                    _dbContext.StockMovements.Add(movement);
                    movementIdsByVariant[variant.VariantId] = movement.Id;
                }

                session.Post(operationTimestampUtc, postedByUserId, movementIdsByVariant);

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return InventoryResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return InventoryResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return InventoryResult.Conflict("ConcurrencyConflict", null, "A stock balance changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("ExecuteStocktakePosting", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("ExecuteStocktakePosting", exception);
                return InventoryResult.Failure("InventoryPersistenceFailure");
            }
        }
    }

    public async Task<InventoryResult> CancelStocktakeAsync(
        Guid sessionId,
        string cancelledByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouseId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            if (!warehouseId.HasValue)
            {
                return InventoryResult.Failure("DefaultWarehouseMissing");
            }

            var session = await _dbContext.StocktakeSessions
                .SingleOrDefaultAsync(s => s.Id == sessionId && s.WarehouseId == warehouseId.Value, cancellationToken);

            if (session is null)
            {
                return InventoryResult.NotFound("StocktakeNotFound");
            }

            if (session.Status != StocktakeStatus.Draft)
            {
                return InventoryResult.Conflict("StocktakeNotDraft", null, "Only Draft stocktake sessions can be cancelled.");
            }

            session.Cancel(operationTimestampUtc, cancelledByUserId);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return InventoryResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return InventoryResult.Cancelled();
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateException("CancelStocktake", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("CancelStocktake", exception);
            return InventoryResult.Failure("InventoryPersistenceFailure");
        }
    }

    internal static InventoryResult MapAppLockResult(object? result)
    {
        if (result is int lockCode)
        {
            return lockCode switch
            {
                >= 0 => InventoryResult.Success(),
                -1 => InventoryResult.Conflict("LockTimeout", null, "Could not acquire inventory lock before timeout."),
                -2 => InventoryResult.Cancelled(),
                -3 => InventoryResult.Conflict("ConcurrencyConflict", null, "Inventory lock acquisition ended in deadlock; please retry."),
                _ => InventoryResult.Failure("LockFailed", $"Inventory lock acquisition failed with code {lockCode}.")
            };
        }

        return InventoryResult.Failure("LockFailed", "Inventory lock acquisition returned an unexpected result.");
    }

    internal static InventoryResult MapSqlError(int errorNumber, string? message)
    {
        if (errorNumber is 2601 or 2627 && message is not null)
        {
            if (message.Contains(InventoryModelConstants.StockMovementOpeningBalanceUniqueIndex, StringComparison.OrdinalIgnoreCase))
            {
                return InventoryResult.Conflict("OpeningBalanceExists", null, "An Opening Balance already exists for this SKU.");
            }

            if (message.Contains(InventoryModelConstants.StockBalanceWarehouseVariantUniqueIndex, StringComparison.OrdinalIgnoreCase))
            {
                return InventoryResult.Conflict("ConcurrencyConflict", null, "A stock balance already exists for this SKU.");
            }

            if (message.Contains(InventoryModelConstants.StocktakeLineSessionVariantUniqueIndex, StringComparison.OrdinalIgnoreCase))
            {
                return InventoryResult.Conflict("DuplicateVariantLine", null, "Duplicate SKU line in stocktake session.");
            }

            if (message.Contains(InventoryModelConstants.OpeningBalanceBatchNumberUniqueIndex, StringComparison.OrdinalIgnoreCase)
                || message.Contains(InventoryModelConstants.StocktakeReferenceNumberUniqueIndex, StringComparison.OrdinalIgnoreCase)
                || message.Contains(InventoryModelConstants.WarehouseCodeUniqueIndex, StringComparison.OrdinalIgnoreCase)
                || message.Contains(InventoryModelConstants.WarehouseIsDefaultUniqueIndex, StringComparison.OrdinalIgnoreCase))
            {
                return InventoryResult.Conflict("ConcurrencyConflict", null, "A uniqueness conflict occurred while saving inventory data.");
            }
        }

        if (errorNumber == 547 && message is not null)
        {
            if (message.Contains(InventoryModelConstants.StockBalanceNonNegativeCheckConstraint, StringComparison.OrdinalIgnoreCase)
                || message.Contains(InventoryModelConstants.StockMovementBalanceAfterNonNegativeCheckConstraint, StringComparison.OrdinalIgnoreCase))
            {
                return InventoryResult.Validation(new InventoryError(
                    "InsufficientStock",
                    null,
                    "Stock balance cannot become negative."));
            }

            if (message.Contains(InventoryModelConstants.StockMovementQuantityPositiveCheckConstraint, StringComparison.OrdinalIgnoreCase))
            {
                return InventoryResult.Validation(new InventoryError(
                    "QuantityPositive",
                    null,
                    "Quantity must be greater than zero."));
            }

            if (message.Contains(InventoryModelConstants.StocktakeLinePhysicalQuantityNonNegativeCheckConstraint, StringComparison.OrdinalIgnoreCase)
                || message.Contains(InventoryModelConstants.StocktakeLineSystemSnapshotNonNegativeCheckConstraint, StringComparison.OrdinalIgnoreCase))
            {
                return InventoryResult.Validation(new InventoryError(
                    "PhysicalQuantityNonNegative",
                    null,
                    "Stocktake quantities cannot be negative."));
            }
        }

        return InventoryResult.Failure("InventoryPersistenceFailure");
    }

    private async Task<Guid?> ResolveDefaultWarehouseIdAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => w.IsDefault && w.IsActive)
            .Select(w => (Guid?)w.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<InventoryResult> AcquireVariantLocksAsync(
        IDbContextTransaction transaction,
        Guid warehouseId,
        IEnumerable<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
            || transaction.GetDbTransaction() is not SqlTransaction sqlTransaction)
        {
            return InventoryResult.Failure("LockFailed", "SQL Server transaction is required for inventory locking.");
        }

        var orderedIds = variantIds.Distinct().OrderBy(id => id).ToList();
        foreach (var variantId in orderedIds)
        {
            await using var command = sqlConnection.CreateCommand();
            command.Transaction = sqlTransaction;
            command.CommandText = """
                DECLARE @result int;
                EXEC @result = sp_getapplock
                    @Resource = @resource,
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction',
                    @LockTimeout = @lockTimeout;
                SELECT @result;
                """;
            command.Parameters.Add(new SqlParameter("@resource", $"ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}"));
            command.Parameters.Add(new SqlParameter("@lockTimeout", AppLockTimeoutMs));

            var rawResult = await command.ExecuteScalarAsync(cancellationToken);
            var mapped = MapAppLockResult(rawResult);
            if (mapped.Outcome != InventoryOutcome.Succeeded)
            {
                _logger.LogWarning(
                    "Inventory app lock acquisition failed for warehouse {WarehouseId} and variant {VariantId} with outcome {Outcome}.",
                    warehouseId,
                    variantId,
                    mapped.Outcome);
                return mapped;
            }
        }

        return InventoryResult.Success();
    }

    private async Task<VariantMetadata?> LoadVariantMetadataAsync(Guid variantId, CancellationToken cancellationToken)
    {
        return await _dbContext.ProductVariants
            .AsNoTracking()
            .Where(v => v.Id == variantId)
            .Select(v => new VariantMetadata(
                v.Id,
                EF.Property<Guid>(v, CatalogModelConstants.ProductIdColumn),
                v.Sku,
                v.Product!.IsActive,
                v.IsActive))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<Dictionary<Guid, VariantMetadata>> LoadVariantsMetadataAsync(
        IReadOnlyCollection<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        return await _dbContext.ProductVariants
            .AsNoTracking()
            .Where(v => variantIds.Contains(v.Id))
            .Select(v => new VariantMetadata(
                v.Id,
                EF.Property<Guid>(v, CatalogModelConstants.ProductIdColumn),
                v.Sku,
                v.Product!.IsActive,
                v.IsActive))
            .ToDictionaryAsync(v => v.VariantId, cancellationToken);
    }

    private async Task<Dictionary<string, string?>> LoadUserNamesAsync(
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<string, string?>(StringComparer.Ordinal);
        }

        return await _dbContext.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.UserName, StringComparer.Ordinal, cancellationToken);
    }

    private static string? GetUserName(IReadOnlyDictionary<string, string?> map, string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return map.GetValueOrDefault(userId);
    }

    private async Task<IDbContextTransaction?> TryBeginTransactionAsync(string operation, CancellationToken cancellationToken)
    {
        try
        {
            return await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure($"{operation}.BeginTransaction", exception);
            return null;
        }
    }

    private InventoryResult MapDbUpdateException(string operation, DbUpdateException exception)
    {
        if (FindSqlException(exception) is { } sqlException)
        {
            var mapped = MapSqlError(sqlException.Number, sqlException.Message);
            if (mapped.Outcome != InventoryOutcome.Failure)
            {
                return mapped;
            }
        }

        LogPersistenceFailure(operation, exception);
        return InventoryResult.Failure("InventoryPersistenceFailure");
    }

    private static InventoryResult<T> MapNonSuccessResult<T>(InventoryResult result)
    {
        return new InventoryResult<T>(result.Outcome, default, result.Errors);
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

    private static async Task RollbackSafelyAsync(IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
        }
        catch (DbException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void LogPersistenceFailure(string operation, Exception exception)
    {
        _logger.LogError(
            "Inventory persistence operation {Operation} failed with {ExceptionType}.",
            operation,
            exception.GetType().FullName);
    }

    private sealed record VariantMetadata(
        Guid VariantId,
        Guid ProductId,
        string Sku,
        bool ProductIsActive,
        bool VariantIsActive);
}
