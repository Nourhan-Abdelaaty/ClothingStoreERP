using System.Data.Common;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure.Catalog;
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
    private readonly IAccountingPostingEngine _postingEngine;
    private readonly ILogger<InventoryStore> _logger;

    public InventoryStore(
        ApplicationDbContext dbContext,
        IAccountingPostingEngine postingEngine,
        ILogger<InventoryStore> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(postingEngine);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _postingEngine = postingEngine;
        _logger = logger;
    }

    public async Task<InventoryResult<WarehouseOptionResult?>> GetDefaultWarehouseAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouse = await _dbContext.Warehouses
                .AsNoTracking()
                .Where(w => w.IsDefault && w.IsActive)
                .Select(w => new WarehouseOptionResult(w.Id, w.Code, w.Name, w.IsActive))
                .SingleOrDefaultAsync(cancellationToken);

            return InventoryResult<WarehouseOptionResult?>.Success(warehouse);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<WarehouseOptionResult?>.Cancelled();
        }
        catch (Exception exception)
        {
            LogPersistenceFailure(nameof(GetDefaultWarehouseAsync), exception);
            return InventoryResult<WarehouseOptionResult?>.Failure("WarehouseLookupFailed");
        }
    }

    public async Task<InventoryResult<IReadOnlyList<WarehouseSummaryResult>>> ListWarehousesAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            var items = await (
                from w in _dbContext.Warehouses.AsNoTracking()
                join u in _dbContext.Users.AsNoTracking()
                    on w.ResponsibleUserId equals u.Id into users
                from u in users.DefaultIfEmpty()
                orderby w.IsDefault descending, w.IsActive descending, w.Code
                select new WarehouseSummaryResult(
                    w.Id,
                    w.Code,
                    w.Name,
                    w.IsDefault,
                    w.IsActive,
                    w.ResponsibleUserId,
                    u != null ? u.UserName : null))
                .ToListAsync(cancellationToken);

            return InventoryResult<IReadOnlyList<WarehouseSummaryResult>>.Success(items);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<IReadOnlyList<WarehouseSummaryResult>>.Cancelled();
        }
        catch (Exception exception)
        {
            LogPersistenceFailure(nameof(ListWarehousesAsync), exception);
            return InventoryResult<IReadOnlyList<WarehouseSummaryResult>>.Failure("WarehouseLookupFailed");
        }
    }

    public async Task<InventoryResult<WarehouseSummaryResult>> GetWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken)
    {
        try
        {
            var item = await (
                from w in _dbContext.Warehouses.AsNoTracking()
                where w.Id == warehouseId
                join u in _dbContext.Users.AsNoTracking()
                    on w.ResponsibleUserId equals u.Id into users
                from u in users.DefaultIfEmpty()
                select new WarehouseSummaryResult(
                    w.Id,
                    w.Code,
                    w.Name,
                    w.IsDefault,
                    w.IsActive,
                    w.ResponsibleUserId,
                    u != null ? u.UserName : null))
                .SingleOrDefaultAsync(cancellationToken);

            return item is null
                ? InventoryResult<WarehouseSummaryResult>.NotFound("WarehouseNotFound")
                : InventoryResult<WarehouseSummaryResult>.Success(item);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<WarehouseSummaryResult>.Cancelled();
        }
        catch (Exception exception)
        {
            LogPersistenceFailure(nameof(GetWarehouseAsync), exception);
            return InventoryResult<WarehouseSummaryResult>.Failure("WarehouseLookupFailed");
        }
    }

    public async Task<InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>> ListWarehouseResponsibleUserOptionsAsync(
        string? includeUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var query = _dbContext.Users.AsNoTracking();
            query = string.IsNullOrWhiteSpace(includeUserId)
                ? query.Where(u => u.IsActive)
                : query.Where(u => u.IsActive || u.Id == includeUserId);

            var users = await query
                .OrderByDescending(u => u.IsActive)
                .ThenBy(u => u.UserName)
                .Select(u => new WarehouseUserOptionResult(
                    u.Id,
                    u.UserName ?? u.Email ?? u.Id,
                    u.IsActive))
                .ToListAsync(cancellationToken);

            return InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>.Success(users);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>.Cancelled();
        }
        catch (Exception exception)
        {
            LogPersistenceFailure(nameof(ListWarehouseResponsibleUserOptionsAsync), exception);
            return InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>.Failure("WarehouseLookupFailed");
        }
    }

    public async Task<InventoryResult<Guid>> CreateWarehouseAsync(
        CreateWarehouseInput input,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var normalizedCode = input.Code.Trim().ToUpperInvariant();
            var codeExists = await _dbContext.Warehouses
                .AsNoTracking()
                .AnyAsync(
                    w => EF.Property<string>(w, InventoryModelConstants.NormalizedCodeColumn) == normalizedCode,
                    cancellationToken);

            if (codeExists)
            {
                return InventoryResult<Guid>.Conflict("WarehouseCodeExists");
            }

            if (!string.IsNullOrWhiteSpace(input.ResponsibleUserId))
            {
                var userExists = await _dbContext.Users
                    .AsNoTracking()
                    .AnyAsync(u => u.Id == input.ResponsibleUserId && u.IsActive, cancellationToken);
                if (!userExists)
                {
                    return InventoryResult<Guid>.Validation(
                        new InventoryError("ResponsibleUserNotFound", nameof(input.ResponsibleUserId), "Selected responsible user was not found or is inactive."));
                }
            }

            var warehouse = Warehouse.Create(
                input.Code,
                input.Name,
                isDefault: false,
                isActive: true,
                responsibleUserId: input.ResponsibleUserId);

            _dbContext.Warehouses.Add(warehouse);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return InventoryResult<Guid>.Success(warehouse.Id);
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return InventoryResult<Guid>.Cancelled();
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            if (FindSqlException(exception) is { Number: 2601 or 2627 })
            {
                return InventoryResult<Guid>.Conflict("WarehouseCodeExists");
            }

            LogPersistenceFailure(nameof(CreateWarehouseAsync), exception);
            return InventoryResult<Guid>.Failure("InventoryPersistenceFailure");
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure(nameof(CreateWarehouseAsync), exception);
            return InventoryResult<Guid>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult> UpdateWarehouseAsync(
        UpdateWarehouseInput input,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var warehouse = await _dbContext.Warehouses
                .SingleOrDefaultAsync(w => w.Id == input.Id, cancellationToken);
            if (warehouse is null)
            {
                return InventoryResult.NotFound("WarehouseNotFound");
            }

            var normalizedCode = input.Code.Trim().ToUpperInvariant();
            var codeExists = await _dbContext.Warehouses
                .AsNoTracking()
                .AnyAsync(
                    w => w.Id != input.Id
                        && EF.Property<string>(w, InventoryModelConstants.NormalizedCodeColumn) == normalizedCode,
                    cancellationToken);

            if (codeExists)
            {
                return InventoryResult.Conflict("WarehouseCodeExists");
            }

            if (!string.IsNullOrWhiteSpace(input.ResponsibleUserId)
                && !string.Equals(input.ResponsibleUserId, warehouse.ResponsibleUserId, StringComparison.Ordinal))
            {
                var userExists = await _dbContext.Users
                    .AsNoTracking()
                    .AnyAsync(u => u.Id == input.ResponsibleUserId && u.IsActive, cancellationToken);
                if (!userExists)
                {
                    return InventoryResult.Validation(
                        new InventoryError("ResponsibleUserNotFound", nameof(input.ResponsibleUserId), "Selected responsible user was not found or is inactive."));
                }
            }

            warehouse.UpdateDetails(input.Code, input.Name, input.ResponsibleUserId);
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
            if (FindSqlException(exception) is { Number: 2601 or 2627 })
            {
                return InventoryResult.Conflict("WarehouseCodeExists");
            }

            LogPersistenceFailure(nameof(UpdateWarehouseAsync), exception);
            return InventoryResult.Failure("InventoryPersistenceFailure");
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure(nameof(UpdateWarehouseAsync), exception);
            return InventoryResult.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult> SetWarehouseActiveAsync(
        Guid warehouseId,
        bool isActive,
        CancellationToken cancellationToken)
    {
        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure(nameof(SetWarehouseActiveAsync), exception);
            return InventoryResult.Failure("InventoryPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                // Serialize with SetDefaultWarehouseAsync so a warehouse cannot be deactivated
                // concurrently while being promoted to default.
                var lockResult = await AcquireDefaultWarehouseLockAsync(transaction, cancellationToken);
                if (lockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return lockResult;
                }

                var warehouse = await _dbContext.Warehouses
                    .SingleOrDefaultAsync(w => w.Id == warehouseId, cancellationToken);
                if (warehouse is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.NotFound("WarehouseNotFound");
                }

                if (warehouse.IsDefault && !isActive)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Conflict("CannotDeactivateDefaultWarehouse");
                }

                warehouse.SetActive(isActive);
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
            catch (Exception exception) when (exception is DbException or DbUpdateException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure(nameof(SetWarehouseActiveAsync), exception);
                return InventoryResult.Failure("InventoryPersistenceFailure");
            }
        }
    }

    public async Task<InventoryResult> SetDefaultWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken)
    {
        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure(nameof(SetDefaultWarehouseAsync), exception);
            return InventoryResult.Failure("InventoryPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var lockResult = await AcquireDefaultWarehouseLockAsync(transaction, cancellationToken);
                if (lockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return lockResult;
                }

                var target = await _dbContext.Warehouses
                    .SingleOrDefaultAsync(w => w.Id == warehouseId, cancellationToken);
                if (target is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.NotFound("WarehouseNotFound");
                }

                if (!target.IsActive)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Validation(
                        new InventoryError("CannotSetInactiveWarehouseAsDefault", nameof(warehouseId), "An inactive warehouse cannot be set as default."));
                }

                if (target.IsDefault)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return InventoryResult.Success();
                }

                var currentDefaults = await _dbContext.Warehouses
                    .Where(w => w.IsDefault && w.Id != warehouseId)
                    .ToListAsync(cancellationToken);

                if (currentDefaults.Count > 0)
                {
                    foreach (var current in currentDefaults)
                    {
                        current.ClearDefault();
                    }

                    // Persist clearing first so the filtered unique index IX_Warehouses_IsDefault is satisfied.
                    await _dbContext.SaveChangesAsync(cancellationToken);
                }

                target.MarkAsDefault();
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
                if (FindSqlException(exception) is { Number: 2601 or 2627 })
                {
                    return InventoryResult.Conflict("ConcurrencyConflict");
                }

                LogPersistenceFailure(nameof(SetDefaultWarehouseAsync), exception);
                return InventoryResult.Failure("InventoryPersistenceFailure");
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure(nameof(SetDefaultWarehouseAsync), exception);
                return InventoryResult.Failure("InventoryPersistenceFailure");
            }
        }
    }

    private async Task<InventoryResult> AcquireDefaultWarehouseLockAsync(
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
            || transaction.GetDbTransaction() is not SqlTransaction sqlTransaction)
        {
            return InventoryResult.Failure("LockFailed", "SQL Server transaction is required for default warehouse locking.");
        }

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
        command.Parameters.Add(new SqlParameter("@resource", DefaultWarehouseProvisioner.AppLockResource));
        command.Parameters.Add(new SqlParameter("@lockTimeout", AppLockTimeoutMs));

        var rawResult = await command.ExecuteScalarAsync(cancellationToken);
        return MapAppLockResult(rawResult);
    }

    public async Task<InventoryResult<PagedResult<VariantStockResult>>> SearchBalancesAsync(
        StockBalanceSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            Guid? filterWarehouseId = null;
            string? filterWarehouseCode = null;
            string? filterWarehouseName = null;
            if (criteria.WarehouseId.HasValue)
            {
                var selectedWarehouse = await _dbContext.Warehouses
                    .AsNoTracking()
                    .Where(w => w.Id == criteria.WarehouseId.Value)
                    .Select(w => new { w.Id, w.Code, w.Name })
                    .SingleOrDefaultAsync(cancellationToken);
                if (selectedWarehouse is null)
                {
                    return InventoryResult<PagedResult<VariantStockResult>>.NotFound("WarehouseNotFound");
                }

                filterWarehouseId = selectedWarehouse.Id;
                filterWarehouseCode = selectedWarehouse.Code;
                filterWarehouseName = selectedWarehouse.Name;
            }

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
                select new
                {
                    Variant = variant,
                    Product = variant.Product!,
                    ProductId = EF.Property<Guid>(variant, CatalogModelConstants.ProductIdColumn),
                    CategoryId = EF.Property<Guid>(variant.Product!, CatalogModelConstants.CategoryIdProperty),
                    CategoryName = variant.Product!.Category.Name,
                    BrandId = EF.Property<Guid?>(variant.Product!, CatalogModelConstants.BrandIdProperty),
                    BrandName = variant.Product!.Brand != null ? variant.Product.Brand.Name : null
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

            var categoryNodes = await CategoryHierarchyQueries.LoadActiveNodesAsync(_dbContext, cancellationToken);
            var categoryPaths = CategoryHierarchy.BuildPathLookup(categoryNodes);

            if (criteria.CategoryId.HasValue)
            {
                var expandedCategoryIds = CategoryHierarchy.ExpandWithDescendants(categoryNodes, [criteria.CategoryId.Value]);
                query = query.Where(row => expandedCategoryIds.Contains(row.CategoryId));
            }

            if (criteria.BrandId.HasValue)
            {
                var brandId = criteria.BrandId.Value;
                query = query.Where(row => row.BrandId == brandId);
            }

            if (criteria.StockState == StockFilterState.InStock)
            {
                var stockBalanceScope = filterWarehouseId.HasValue
                    ? _dbContext.StockBalances.AsNoTracking().Where(b => b.WarehouseId == filterWarehouseId.Value)
                    : _dbContext.StockBalances.AsNoTracking();
                query = query.Where(row =>
                    (stockBalanceScope
                        .Where(b => b.ProductVariantId == row.Variant.Id)
                        .Sum(b => (decimal?)b.QuantityOnHand) ?? 0m) > 0m);
            }
            else if (criteria.StockState == StockFilterState.OutOfStock)
            {
                var stockBalanceScope = filterWarehouseId.HasValue
                    ? _dbContext.StockBalances.AsNoTracking().Where(b => b.WarehouseId == filterWarehouseId.Value)
                    : _dbContext.StockBalances.AsNoTracking();
                query = query.Where(row =>
                    (stockBalanceScope
                        .Where(b => b.ProductVariantId == row.Variant.Id)
                        .Sum(b => (decimal?)b.QuantityOnHand) ?? 0m) == 0m);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var pagedVariants = await query
                .OrderBy(row => row.Product.Name)
                .ThenBy(row => row.Variant.Sku)
                .Skip(skip)
                .Take(criteria.PageSize)
                .Select(row => new
                {
                    row.Variant.Id,
                    row.ProductId,
                    ProductName = row.Product.Name,
                    row.CategoryId,
                    row.CategoryName,
                    row.BrandName,
                    row.Variant.Sku,
                    row.Variant.Barcode,
                    row.Variant.Size,
                    row.Variant.Color,
                    ProductIsActive = row.Product.IsActive,
                    VariantIsActive = row.Variant.IsActive
                })
                .ToListAsync(cancellationToken);

            var pagedVariantIds = pagedVariants.Select(v => v.Id).Distinct().ToList();
            var balancesByVariant = pagedVariantIds.Count == 0
                ? []
                : await (filterWarehouseId.HasValue
                    ? _dbContext.StockBalances.AsNoTracking()
                        .Where(b => b.WarehouseId == filterWarehouseId.Value && pagedVariantIds.Contains(b.ProductVariantId))
                    : _dbContext.StockBalances.AsNoTracking()
                        .Where(b => pagedVariantIds.Contains(b.ProductVariantId)))
                    .GroupBy(b => b.ProductVariantId)
                    .Select(g => new
                    {
                        ProductVariantId = g.Key,
                        QuantityOnHand = g.Sum(x => x.QuantityOnHand),
                        RemainingValue = g.Sum(x => x.RemainingValue),
                        UpdatedAtUtc = (DateTimeOffset?)g.Max(x => x.UpdatedAtUtc)
                    })
                    .ToDictionaryAsync(x => x.ProductVariantId, cancellationToken);

            var unitNames = await LoadBaseUnitNamesAsync(pagedVariantIds, cancellationToken);

            var items = pagedVariants
                .Select(row =>
                {
                    var hasBalance = balancesByVariant.TryGetValue(row.Id, out var bal);
                    var quantityOnHand = hasBalance ? bal!.QuantityOnHand : 0m;
                    var remainingValue = hasBalance ? bal!.RemainingValue : 0m;
                    var updatedAtUtc = hasBalance ? bal!.UpdatedAtUtc : null;
                    var avgUnitCost = quantityOnHand > 0m
                        ? Math.Round(remainingValue / quantityOnHand, 2, MidpointRounding.AwayFromZero)
                        : (decimal?)null;
                    unitNames.TryGetValue(row.Id, out var baseUnitName);

                    return new VariantStockResult(
                        row.Id,
                        row.ProductId,
                        row.ProductName,
                        row.CategoryName,
                        row.BrandName,
                        row.Sku,
                        row.Barcode,
                        row.Size,
                        row.Color,
                        row.ProductIsActive,
                        row.VariantIsActive,
                        quantityOnHand,
                        updatedAtUtc,
                        remainingValue,
                        avgUnitCost,
                        baseUnitName,
                        filterWarehouseId,
                        filterWarehouseCode,
                        filterWarehouseName,
                        categoryPaths.GetValueOrDefault(row.CategoryId, row.CategoryName));
                })
                .ToList();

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
            var product = await _dbContext.Products
                .AsNoTracking()
                .Where(candidate => candidate.Id == productId)
                .Select(candidate => new
                {
                    candidate.Id,
                    candidate.Name,
                    CategoryId = EF.Property<Guid>(candidate, CatalogModelConstants.CategoryIdProperty),
                    CategoryName = candidate.Category.Name,
                    BrandName = candidate.Brand != null ? candidate.Brand.Name : null,
                    candidate.IsActive
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (product is null)
            {
                return InventoryResult<ProductStockResult>.NotFound("ProductNotFound");
            }

            var categoryNodes = await CategoryHierarchyQueries.LoadActiveNodesAsync(_dbContext, cancellationToken);
            var categoryPath = CategoryHierarchy.BuildPathLookup(categoryNodes)
                .GetValueOrDefault(product.CategoryId, product.CategoryName);

            var variantRows = await _dbContext.ProductVariants.AsNoTracking()
                .Where(v => EF.Property<Guid>(v, CatalogModelConstants.ProductIdColumn) == productId)
                .OrderBy(v => v.Sku)
                .Select(v => new
                {
                    v.Id,
                    v.Sku,
                    v.Barcode,
                    v.Size,
                    v.Color,
                    v.IsActive
                })
                .ToListAsync(cancellationToken);

            var balancesByVariant = await _dbContext.StockBalances.AsNoTracking()
                .Where(b => b.ProductId == productId)
                .GroupBy(b => b.ProductVariantId)
                .Select(g => new
                {
                    ProductVariantId = g.Key,
                    QuantityOnHand = g.Sum(x => x.QuantityOnHand),
                    RemainingValue = g.Sum(x => x.RemainingValue),
                    UpdatedAtUtc = (DateTimeOffset?)g.Max(x => x.UpdatedAtUtc)
                })
                .ToDictionaryAsync(x => x.ProductVariantId, cancellationToken);

            var unitNames = await LoadBaseUnitNamesAsync(variantRows.Select(v => v.Id), cancellationToken);

            var variants = variantRows
                .Select(variant =>
                {
                    var hasBalance = balancesByVariant.TryGetValue(variant.Id, out var bal);
                    var quantityOnHand = hasBalance ? bal!.QuantityOnHand : 0m;
                    var remainingValue = hasBalance ? bal!.RemainingValue : 0m;
                    var updatedAtUtc = hasBalance ? bal!.UpdatedAtUtc : null;
                    var avgUnitCost = quantityOnHand > 0m
                        ? Math.Round(remainingValue / quantityOnHand, 2, MidpointRounding.AwayFromZero)
                        : (decimal?)null;
                    unitNames.TryGetValue(variant.Id, out var baseUnitName);

                    return new VariantStockResult(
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
                        quantityOnHand,
                        updatedAtUtc,
                        remainingValue,
                        avgUnitCost,
                        baseUnitName,
                        CategoryPath: categoryPath);
                })
                .ToList();

            var warehouses = await _dbContext.Warehouses.AsNoTracking()
                .OrderByDescending(w => w.IsDefault)
                .ThenBy(w => w.Code)
                .Select(w => new { w.Id, w.Code, w.Name })
                .ToListAsync(cancellationToken);

            var balancesByWarehouse = await _dbContext.StockBalances.AsNoTracking()
                .Where(b => b.ProductId == productId)
                .GroupBy(b => b.WarehouseId)
                .Select(g => new
                {
                    WarehouseId = g.Key,
                    QuantityOnHand = g.Sum(x => x.QuantityOnHand),
                    RemainingValue = g.Sum(x => x.RemainingValue),
                    UpdatedAtUtc = (DateTimeOffset?)g.Max(x => x.UpdatedAtUtc)
                })
                .ToDictionaryAsync(x => x.WarehouseId, cancellationToken);

            var warehouseTotals = warehouses
                .Select(warehouse =>
                {
                    var hasBalance = balancesByWarehouse.TryGetValue(warehouse.Id, out var bal);
                    return new VariantWarehouseStockResult(
                        warehouse.Id,
                        warehouse.Code,
                        warehouse.Name,
                        hasBalance ? bal!.QuantityOnHand : 0m,
                        hasBalance ? bal!.RemainingValue : 0m,
                        hasBalance ? bal!.UpdatedAtUtc : null);
                })
                .ToList();

            var totalQuantity = variants.Sum(v => v.QuantityOnHand);

            return InventoryResult<ProductStockResult>.Success(new ProductStockResult(
                product.Id,
                product.Name,
                product.CategoryName,
                product.BrandName,
                product.IsActive,
                totalQuantity,
                variants,
                warehouseTotals,
                categoryPath));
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
        CancellationToken cancellationToken,
        Guid? warehouseId = null)
    {
        try
        {
            var (resolvedWarehouseId, warehouseError) = await ResolveActiveWarehouseIdAsync(warehouseId, cancellationToken);
            if (!resolvedWarehouseId.HasValue)
            {
                return InventoryResult<VariantStockResult>.Failure(warehouseError ?? "DefaultWarehouseMissing");
            }

            var activeWarehouseId = resolvedWarehouseId.Value;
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
            var hasSku = !string.IsNullOrWhiteSpace(criteria.Sku);
            var skuNormalized = hasSku ? criteria.Sku!.Trim().ToUpperInvariant() : null;
            var hasBarcode = !string.IsNullOrWhiteSpace(criteria.Barcode);
            var barcodeFilter = criteria.Barcode;
            var hasUser = !string.IsNullOrWhiteSpace(criteria.PerformedByUserId);
            var userFilter = criteria.PerformedByUserId;

            var movementsSource = _dbContext.StockMovements.AsNoTracking();
            if (criteria.WarehouseId.HasValue)
            {
                var filterWhId = criteria.WarehouseId.Value;
                movementsSource = movementsSource.Where(m => m.WarehouseId == filterWhId);
            }

            if (criteria.StockTransferId.HasValue)
            {
                var filterTransferId = criteria.StockTransferId.Value;
                movementsSource = movementsSource.Where(m => m.StockTransferId == filterTransferId);
            }

            var query =
                from movement in movementsSource
                join warehouse in _dbContext.Warehouses.AsNoTracking()
                    on movement.WarehouseId equals warehouse.Id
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
                    WarehouseCode = warehouse.Code,
                    WarehouseName = warehouse.Name,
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
                    row.Movement.PurchaseReturnId,
                    row.Movement.UnitCostSnapshot,
                    row.Movement.TotalCost,
                    row.Movement.ValueBalanceAfter,
                    row.Movement.AdjustmentCategory,
                    null,
                    row.Movement.SalesInvoiceId,
                    row.Movement.SalesReturnId,
                    row.Movement.StockTransferId,
                    row.WarehouseCode,
                    row.WarehouseName))
                .ToListAsync(cancellationToken);

            var unitNames = await LoadBaseUnitNamesAsync(items.Select(i => i.ProductVariantId), cancellationToken);
            if (unitNames.Count > 0)
            {
                items = items
                    .Select(i => unitNames.TryGetValue(i.ProductVariantId, out var u) ? i with { BaseUnitName = u } : i)
                    .ToList();
            }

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
        CancellationToken cancellationToken,
        Guid? warehouseId = null)
    {
        try
        {
            var batches = _dbContext.OpeningBalanceBatches.AsNoTracking();
            if (warehouseId.HasValue && warehouseId.Value != Guid.Empty)
            {
                var filterWarehouseId = warehouseId.Value;
                batches = batches.Where(b => b.WarehouseId == filterWarehouseId);
            }

            var query =
                from batch in batches
                join warehouse in _dbContext.Warehouses.AsNoTracking()
                    on batch.WarehouseId equals warehouse.Id
                join user in _dbContext.Users.AsNoTracking()
                    on batch.PerformedByUserId equals user.Id into users
                from user in users.DefaultIfEmpty()
                select new
                {
                    Batch = batch,
                    WarehouseCode = warehouse.Code,
                    WarehouseName = warehouse.Name,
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
                    row.UserName,
                    row.Batch.WarehouseId,
                    row.WarehouseCode,
                    row.WarehouseName))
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
            var batch = await (
                from candidate in _dbContext.OpeningBalanceBatches.AsNoTracking()
                    .Where(b => b.Id == batchId)
                join warehouse in _dbContext.Warehouses.AsNoTracking()
                    on candidate.WarehouseId equals warehouse.Id
                join user in _dbContext.Users.AsNoTracking()
                    on candidate.PerformedByUserId equals user.Id into users
                from user in users.DefaultIfEmpty()
                select new
                {
                    candidate.Id,
                    candidate.WarehouseId,
                    WarehouseCode = warehouse.Code,
                    WarehouseName = warehouse.Name,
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
                    user != null ? user.UserName : null,
                    movement.PurchaseInvoiceId,
                    movement.PurchaseReturnId,
                    movement.UnitCostSnapshot,
                    movement.TotalCost,
                    movement.ValueBalanceAfter,
                    movement.AdjustmentCategory,
                    null,
                    movement.SalesInvoiceId,
                    movement.SalesReturnId,
                    movement.StockTransferId,
                    batch.WarehouseCode,
                    batch.WarehouseName))
                .ToListAsync(cancellationToken);

            var unitNames = await LoadBaseUnitNamesAsync(movements.Select(m => m.ProductVariantId), cancellationToken);
            if (unitNames.Count > 0)
            {
                movements = movements
                    .Select(m => unitNames.TryGetValue(m.ProductVariantId, out var u) ? m with { BaseUnitName = u } : m)
                    .ToList();
            }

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
                    movements,
                    batch.WarehouseId,
                    batch.WarehouseCode,
                    batch.WarehouseName));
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
            var sessionsQuery = _dbContext.StocktakeSessions
                .AsNoTracking();

            if (status.HasValue)
            {
                var filterStatus = status.Value;
                sessionsQuery = sessionsQuery.Where(s => s.Status == filterStatus);
            }

            var totalCount = await sessionsQuery.CountAsync(cancellationToken);
            var skip = (pageNumber - 1) * pageSize;

            var pageSessions = await (
                from s in sessionsQuery
                join w in _dbContext.Warehouses.AsNoTracking() on s.WarehouseId equals w.Id
                orderby s.StartedAtUtc descending, s.Id
                select new
                {
                    s.Id,
                    s.WarehouseId,
                    WarehouseCode = w.Code,
                    WarehouseName = w.Name,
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
                .Skip(skip)
                .Take(pageSize)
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
                    GetUserName(userNames, s.CancelledByUserId),
                    s.WarehouseId,
                    s.WarehouseCode,
                    s.WarehouseName))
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
            var session = await (
                from s in _dbContext.StocktakeSessions.AsNoTracking()
                    .Where(s => s.Id == sessionId)
                join w in _dbContext.Warehouses.AsNoTracking() on s.WarehouseId equals w.Id
                select new
                {
                    s.Id,
                    s.WarehouseId,
                    WarehouseCode = w.Code,
                    WarehouseName = w.Name,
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
                    line.Notes,
                    line.TotalValue))
                .ToListAsync(cancellationToken);

            var unitNames = await LoadBaseUnitNamesAsync(lines.Select(l => l.ProductVariantId), cancellationToken);
            if (unitNames.Count > 0)
            {
                lines = lines
                    .Select(l => unitNames.TryGetValue(l.ProductVariantId, out var u) ? l with { BaseUnitName = u } : l)
                    .ToList();
            }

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
                    productTotals,
                    session.WarehouseId,
                    session.WarehouseCode,
                    session.WarehouseName));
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
                var (warehouseId, warehouseError) = await ResolveActiveWarehouseIdAsync(input.WarehouseId, cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult<Guid>.Failure(warehouseError!);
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

                var accountingSettings = await GetInventoryAccountingSettingsAsync(cancellationToken);
                if (accountingSettings?.CutoverDate.HasValue != true)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult<Guid>.Conflict(
                        "CutoverDateNotConfigured",
                        nameof(input.TotalValue),
                        "Accounting cutover date must be configured before posting inventory adjustments.");
                }
                var isInventoryAccountingActive = true;

                StockMovementCostResult costResult;
                AdjustmentCategory? resolvedCategory = null;
                try
                {
                    if (input.Direction == StockMovementDirection.Increase)
                    {
                        if (!input.TotalValue.HasValue)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return InventoryResult<Guid>.Validation(new InventoryError(
                                "CostBasisRequired",
                                nameof(input.TotalValue),
                                "Total value is required for manual stock increases."));
                        }

                        var valueError = ValidatePositiveTotalValueWhenActive(
                            isInventoryAccountingActive,
                            input.TotalValue.Value,
                            nameof(input.TotalValue),
                            variant.Sku);
                        if (valueError is not null)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapNonSuccessResult<Guid>(valueError);
                        }

                        costResult = balance.ApplyIncreaseWithValue(input.Quantity, input.TotalValue.Value, operationTimestampUtc);
                    }
                    else
                    {
                        resolvedCategory = input.AdjustmentCategory ?? AdjustmentCategory.Shortage;
                        costResult = balance.ApplyDecreaseAtCurrentMwac(input.Quantity, operationTimestampUtc);
                    }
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
                catch (InvalidInventoryCostStateException costStateEx)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult<Guid>.Conflict("InvalidInventoryCostState", nameof(input.Quantity), costStateEx.Message);
                }
                catch (NegativeInventoryValueException negValEx)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult<Guid>.Conflict("InventoryValueWouldBecomeNegative", nameof(input.Quantity), negValEx.Message);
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
                    costResult.BalanceAfter,
                    input.Reason,
                    operationTimestampUtc,
                    performedByUserId,
                    input.Notes,
                    costResult,
                    resolvedCategory);

                if (isNewBalance)
                {
                    _dbContext.StockBalances.Add(balance);
                }

                _dbContext.StockMovements.Add(movement);
                await _dbContext.SaveChangesAsync(cancellationToken);

                // Phase 9 (Task 9.1b): Centralized GL posting (gated by AccountingSettings.IsInventoryIntegrationActive).
                if (isInventoryAccountingActive)
                {
                    JournalPostingRequest? postingRequest;
                    try
                    {
                        postingRequest = InventoryPostingBuilder.BuildManualAdjustmentRequest(
                            movement,
                            operationTimestampUtc,
                            performedByUserId);
                    }
                    catch (InvalidInventoryCostStateException costStateEx)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return InventoryResult<Guid>.Conflict("InvalidInventoryCostState", nameof(input.Quantity), costStateEx.Message);
                    }

                    if (postingRequest is not null)
                    {
                        var postResult = await _postingEngine.PostAsync(postingRequest, cancellationToken);
                        if (!postResult.Succeeded)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapPostingFailure<Guid>(postResult);
                        }
                    }
                }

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
                var (warehouseId, warehouseError) = await ResolveActiveWarehouseIdAsync(input.WarehouseId, cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult<Guid>.Failure(warehouseError!);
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

                // Always-on unified integration: Inventory Opening Balance owns both the Inventory Ledger
                // and its GL journal entry (Dr INVENTORY / Cr OPENING_BALANCE_EQUITY) in one atomic transaction.
                var accountingSettings = await GetInventoryAccountingSettingsAsync(cancellationToken);
                var entryDate = DateOnly.FromDateTime(operationTimestampUtc.UtcDateTime);
                if (accountingSettings is null || !accountingSettings.CutoverDate.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult<Guid>.Conflict(
                        "CutoverDateNotConfigured",
                        message: "Accounting cutover date must be configured before posting opening balances.");
                }

                var ownershipGuardError = ValidateInventoryOpeningBalanceOwnership(entryDate, accountingSettings);
                if (ownershipGuardError is not null)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return MapNonSuccessResult<Guid>(ownershipGuardError);
                }

                var isInventoryAccountingActive = true;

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

                    if (!line.TotalValue.HasValue)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return InventoryResult<Guid>.Validation(new InventoryError(
                            "CostBasisRequired",
                            nameof(line.TotalValue),
                            $"Total value is required for opening balance SKU '{variant.Sku}'."));
                    }

                    if (line.Quantity > 0m)
                    {
                        var valueError = ValidatePositiveTotalValueWhenActive(
                            isInventoryAccountingActive,
                            line.TotalValue.Value,
                            nameof(line.TotalValue),
                            variant.Sku);
                        if (valueError is not null)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapNonSuccessResult<Guid>(valueError);
                        }
                    }

                    StockMovementCostResult costResult;
                    try
                    {
                        costResult = balance.ApplyIncreaseWithValue(
                            line.Quantity,
                            line.TotalValue.Value,
                            operationTimestampUtc);
                    }
                    catch (InvalidInventoryCostStateException costStateEx)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return InventoryResult<Guid>.Conflict("InvalidInventoryCostState", nameof(line.TotalValue), costStateEx.Message);
                    }

                    var movement = StockMovement.CreateOpeningBalance(
                        warehouseId.Value,
                        variant.ProductId,
                        variant.VariantId,
                        variant.Sku,
                        line.Quantity,
                        costResult.BalanceAfter,
                        batchId,
                        operationTimestampUtc,
                        performedByUserId,
                        notes: input.Notes,
                        cost: costResult);
                    movements.Add(movement);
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

                if (isInventoryAccountingActive)
                {
                    JournalPostingRequest? postingRequest;
                    try
                    {
                        postingRequest = InventoryPostingBuilder.BuildOpeningBalanceBatchRequest(
                            batch,
                            operationTimestampUtc,
                            performedByUserId);
                    }
                    catch (InvalidInventoryCostStateException costStateEx)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return InventoryResult<Guid>.Conflict("InvalidInventoryCostState", nameof(input.Lines), costStateEx.Message);
                    }

                    if (postingRequest is not null)
                    {
                        // If entered before the cutover date, align the GL entry date to CutoverDate so PostingEngine accepts it.
                        var effectiveEntryDate = accountingSettings!.CutoverDate!.Value > entryDate
                            ? accountingSettings.CutoverDate.Value
                            : entryDate;
                        if (postingRequest.EntryDate != effectiveEntryDate)
                        {
                            postingRequest = postingRequest with { EntryDate = effectiveEntryDate };
                        }

                        var postResult = await _postingEngine.PostAsync(postingRequest, cancellationToken);
                        if (!postResult.Succeeded)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapPostingFailure<Guid>(postResult);
                        }
                    }
                }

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
                var (warehouseId, warehouseError) = await ResolveActiveWarehouseIdAsync(input.WarehouseId, cancellationToken);
                if (!warehouseId.HasValue)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult<Guid>.Failure(warehouseError!);
                }

                var variantsQuery = _dbContext.ProductVariants.AsNoTracking();
                if (input.ScopeType == StocktakeScopeType.AllActive)
                {
                    variantsQuery = variantsQuery.Where(v => v.IsActive && v.Product!.IsActive);
                }
                else
                {
                    var productIds = input.ProductIds?.Where(id => id != Guid.Empty).Distinct().ToList() ?? [];
                    var rawCategoryIds = input.CategoryIds?.Where(id => id != Guid.Empty).Distinct().ToList() ?? [];
                    var categoryIds = rawCategoryIds.Count > 0
                        ? CategoryHierarchy.ExpandWithDescendants(
                            await CategoryHierarchyQueries.LoadActiveNodesAsync(_dbContext, cancellationToken),
                            rawCategoryIds).ToList()
                        : [];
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
                // Phase 9 (Task 9.1c / DEC-09-03): Acquire Stocktake Session Lock BEFORE loading/checking session status.
                var sessionLockResult = await AcquireStocktakeSessionLockAsync(
                    transaction,
                    input.SessionId,
                    cancellationToken);
                if (sessionLockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return sessionLockResult;
                }

                var session = await _dbContext.StocktakeSessions
                    .Include(s => s.Lines)
                    .SingleOrDefaultAsync(s => s.Id == input.SessionId, cancellationToken);

                if (session is null)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult.NotFound("StocktakeNotFound");
                }

                var warehouseId = (Guid?)session.WarehouseId;

                if (session.Status != StocktakeStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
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
                        lineInput.Notes,
                        lineInput.TotalValue);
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
                // Phase 9 (Task 9.1c / DEC-09-03): Acquire Stocktake Session Lock BEFORE loading/checking session status.
                var sessionLockResult = await AcquireStocktakeSessionLockAsync(
                    transaction,
                    sessionId,
                    cancellationToken);
                if (sessionLockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return sessionLockResult;
                }

                var session = await _dbContext.StocktakeSessions
                    .Include(s => s.Lines)
                    .SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);

                if (session is null)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult.NotFound("StocktakeNotFound");
                }

                var warehouseId = (Guid?)session.WarehouseId;

                if (session.Status != StocktakeStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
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
                // Phase 9 (Task 9.1c / DEC-09-03): Acquire Stocktake Session Lock BEFORE loading/checking session status.
                var sessionLockResult = await AcquireStocktakeSessionLockAsync(
                    transaction,
                    sessionId,
                    cancellationToken);
                if (sessionLockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return sessionLockResult;
                }

                var session = await _dbContext.StocktakeSessions
                    .Include(s => s.Lines)
                    .SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);

                if (session is null)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult.NotFound("StocktakeNotFound");
                }

                var warehouseId = (Guid?)session.WarehouseId;

                if (session.Status != StocktakeStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult.Conflict("StocktakeNotDraft", null, "Only Draft stocktake sessions can be posted.");
                }

                if (session.Lines.Any(line => !line.PhysicalQuantity.HasValue))
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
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

                var accountingSettings = await GetInventoryAccountingSettingsAsync(cancellationToken);
                if (accountingSettings?.CutoverDate.HasValue != true)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult.Conflict(
                        "CutoverDateNotConfigured",
                        message: "Accounting cutover date must be configured before posting stocktake sessions.");
                }
                var isInventoryAccountingActive = true;

                var movementIdsByVariant = new Dictionary<Guid, Guid>();
                var varianceMovements = new List<StockMovement>();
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

                    StockMovementCostResult costResult;
                    try
                    {
                        if (direction == StockMovementDirection.Increase)
                        {
                            if (balance.QuantityOnHand == 0m)
                            {
                                if (!line.TotalValue.HasValue)
                                {
                                    await RollbackSafelyAsync(transaction);
                                    _dbContext.ChangeTracker.Clear();
                                    return InventoryResult.Validation(new InventoryError(
                                        "CostBasisRequired",
                                        nameof(line.TotalValue),
                                        $"Total value is required for zero-stock surplus on SKU '{variant.Sku}'.",
                                        variant.Sku));
                                }

                                // Drift check guarantees SystemQuantitySnapshot == balance.QuantityOnHand (== 0m).
                                var valueError = ValidatePositiveTotalValueWhenActive(
                                    isInventoryAccountingActive,
                                    line.TotalValue.Value,
                                    nameof(line.TotalValue),
                                    variant.Sku);
                                if (valueError is not null)
                                {
                                    await RollbackSafelyAsync(transaction);
                                    _dbContext.ChangeTracker.Clear();
                                    return valueError;
                                }

                                costResult = balance.ApplyIncreaseWithValue(delta, line.TotalValue.Value, operationTimestampUtc);
                            }
                            else
                            {
                                costResult = balance.ApplyIncreaseAtCurrentMwac(delta, operationTimestampUtc);
                            }
                        }
                        else
                        {
                            costResult = balance.ApplyDecreaseAtCurrentMwac(delta, operationTimestampUtc);
                        }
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
                    catch (InvalidInventoryCostStateException costStateEx)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return InventoryResult.Conflict("InvalidInventoryCostState", null, costStateEx.Message);
                    }
                    catch (NegativeInventoryValueException negValEx)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return InventoryResult.Conflict("InventoryValueWouldBecomeNegative", null, negValEx.Message);
                    }

                    var movement = StockMovement.CreateStocktakeVariance(
                        warehouseId.Value,
                        variant.ProductId,
                        variant.VariantId,
                        variant.Sku,
                        direction,
                        delta,
                        costResult.BalanceAfter,
                        session.Id,
                        operationTimestampUtc,
                        postedByUserId,
                        notes: line.Notes ?? session.Notes,
                        cost: costResult);

                    _dbContext.StockMovements.Add(movement);
                    movementIdsByVariant[variant.VariantId] = movement.Id;
                    varianceMovements.Add(movement);
                }

                session.Post(operationTimestampUtc, postedByUserId, movementIdsByVariant);

                await _dbContext.SaveChangesAsync(cancellationToken);

                // Phase 9 (Task 9.1b): Centralized GL posting (0, 1, or 2 Stocktake JEs; zero-variance is a no-op).
                if (varianceMovements.Count > 0 && isInventoryAccountingActive)
                {
                    IReadOnlyList<JournalPostingRequest> postingRequests;
                    try
                    {
                        postingRequests = InventoryPostingBuilder.BuildStocktakeRequests(
                            session,
                            varianceMovements,
                            operationTimestampUtc,
                            postedByUserId);
                    }
                    catch (InvalidInventoryCostStateException costStateEx)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return InventoryResult.Conflict("InvalidInventoryCostState", null, costStateEx.Message);
                    }

                    foreach (var postingRequest in postingRequests)
                    {
                        var postResult = await _postingEngine.PostAsync(postingRequest, cancellationToken);
                        if (!postResult.Succeeded)
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return MapPostingFailure(postResult);
                        }
                    }
                }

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
        var transaction = await TryBeginTransactionAsync("CancelStocktake", cancellationToken);
        if (transaction is null)
        {
            return InventoryResult.Failure("InventoryPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                // Phase 9 (Task 9.1c / DEC-09-03): Acquire Stocktake Session Lock BEFORE loading/checking session status.
                var sessionLockResult = await AcquireStocktakeSessionLockAsync(
                    transaction,
                    sessionId,
                    cancellationToken);
                if (sessionLockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return sessionLockResult;
                }

                var session = await _dbContext.StocktakeSessions
                    .SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);

                if (session is null)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult.NotFound("StocktakeNotFound");
                }

                if (session.Status != StocktakeStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return InventoryResult.Conflict("StocktakeNotDraft", null, "Only Draft stocktake sessions can be cancelled.");
                }

                session.Cancel(operationTimestampUtc, cancelledByUserId);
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
                return InventoryResult.Conflict("ConcurrencyConflict", null, "The stocktake session changed concurrently. Please retry.");
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("CancelStocktake", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("CancelStocktake", exception);
                return InventoryResult.Failure("InventoryPersistenceFailure");
            }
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

    private async Task<(Guid? WarehouseId, string? ErrorCode)> ResolveActiveWarehouseIdAsync(
        Guid? requestedWarehouseId,
        CancellationToken cancellationToken)
    {
        if (!requestedWarehouseId.HasValue || requestedWarehouseId.Value == Guid.Empty)
        {
            var defaultId = await ResolveDefaultWarehouseIdAsync(cancellationToken);
            return defaultId.HasValue
                ? (defaultId.Value, null)
                : (null, "DefaultWarehouseMissing");
        }

        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => w.Id == requestedWarehouseId.Value)
            .Select(w => new { w.Id, w.IsActive })
            .SingleOrDefaultAsync(cancellationToken);

        if (warehouse is null)
        {
            return (null, "WarehouseNotFound");
        }

        if (!warehouse.IsActive)
        {
            return (null, "WarehouseInactive");
        }

        return (warehouse.Id, null);
    }

    public async Task<InventoryResult<PagedResult<StockTransferSummaryResult>>> ListStockTransfersAsync(
        StockTransferStatus? status,
        Guid? warehouseId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken)
    {
        try
        {
            var query = _dbContext.StockTransfers.AsNoTracking();
            if (status.HasValue)
            {
                var filterStatus = status.Value;
                query = query.Where(t => t.Status == filterStatus);
            }

            if (warehouseId.HasValue && warehouseId.Value != Guid.Empty)
            {
                var filterWh = warehouseId.Value;
                query = query.Where(t => t.FromWarehouseId == filterWh || t.ToWarehouseId == filterWh);
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (pageNumber - 1) * pageSize;

            var pageRows = await (
                from t in query
                join fw in _dbContext.Warehouses.AsNoTracking() on t.FromWarehouseId equals fw.Id
                join tw in _dbContext.Warehouses.AsNoTracking() on t.ToWarehouseId equals tw.Id
                orderby t.TransferDate descending, t.CreatedAtUtc descending, t.Id
                select new
                {
                    t.Id,
                    t.TransferNumber,
                    t.FromWarehouseId,
                    FromCode = fw.Code,
                    FromName = fw.Name,
                    t.ToWarehouseId,
                    ToCode = tw.Code,
                    ToName = tw.Name,
                    t.TransferDate,
                    t.Status,
                    LineCount = t.Lines.Count,
                    TotalQuantity = t.Lines.Sum(l => (decimal?)l.Quantity) ?? 0m,
                    TotalCost = t.Lines.Sum(l => l.TotalCost) ?? 0m,
                    t.CreatedAtUtc,
                    t.CreatedByUserId,
                    t.PostedAtUtc,
                    t.PostedByUserId
                })
                .Skip(skip)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            var userIds = pageRows
                .SelectMany(r => new[] { r.CreatedByUserId, r.PostedByUserId })
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var userNames = await LoadUserNamesAsync(userIds, cancellationToken);

            var items = pageRows
                .Select(r => new StockTransferSummaryResult(
                    r.Id,
                    r.TransferNumber,
                    r.FromWarehouseId,
                    r.FromCode,
                    r.FromName,
                    r.ToWarehouseId,
                    r.ToCode,
                    r.ToName,
                    r.TransferDate,
                    r.Status,
                    r.LineCount,
                    r.TotalQuantity,
                    r.TotalCost,
                    r.CreatedAtUtc,
                    GetUserName(userNames, r.CreatedByUserId),
                    r.PostedAtUtc,
                    GetUserName(userNames, r.PostedByUserId)))
                .ToList();

            return InventoryResult<PagedResult<StockTransferSummaryResult>>.Success(
                new PagedResult<StockTransferSummaryResult>(items, pageNumber, pageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<PagedResult<StockTransferSummaryResult>>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure(nameof(ListStockTransfersAsync), exception);
            return InventoryResult<PagedResult<StockTransferSummaryResult>>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult<StockTransferDetailResult>> GetStockTransferAsync(
        Guid transferId,
        CancellationToken cancellationToken)
    {
        try
        {
            var header = await (
                from t in _dbContext.StockTransfers.AsNoTracking().Where(t => t.Id == transferId)
                join fw in _dbContext.Warehouses.AsNoTracking() on t.FromWarehouseId equals fw.Id
                join tw in _dbContext.Warehouses.AsNoTracking() on t.ToWarehouseId equals tw.Id
                select new
                {
                    t.Id,
                    t.TransferNumber,
                    t.FromWarehouseId,
                    FromCode = fw.Code,
                    FromName = fw.Name,
                    t.ToWarehouseId,
                    ToCode = tw.Code,
                    ToName = tw.Name,
                    t.TransferDate,
                    t.Status,
                    t.Notes,
                    t.CreatedAtUtc,
                    t.CreatedByUserId,
                    t.PostedAtUtc,
                    t.PostedByUserId,
                    t.CancelledAtUtc,
                    t.CancelledByUserId
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (header is null)
            {
                return InventoryResult<StockTransferDetailResult>.NotFound("StockTransferNotFound");
            }

            var lines = await (
                from l in _dbContext.StockTransferLines.AsNoTracking().Where(l => l.StockTransferId == transferId)
                join p in _dbContext.Products.AsNoTracking() on l.ProductId equals p.Id
                join v in _dbContext.ProductVariants.AsNoTracking() on l.ProductVariantId equals v.Id
                orderby p.Name, l.SkuSnapshot
                select new StockTransferLineResult(
                    l.Id,
                    l.ProductId,
                    p.Name,
                    l.ProductVariantId,
                    l.SkuSnapshot,
                    v.Size,
                    v.Color,
                    l.Quantity,
                    l.UnitCostSnapshot,
                    l.TotalCost,
                    l.Notes))
                .ToListAsync(cancellationToken);

            var unitNames = await LoadBaseUnitNamesAsync(lines.Select(l => l.ProductVariantId), cancellationToken);
            if (unitNames.Count > 0)
            {
                lines = lines
                    .Select(l => unitNames.TryGetValue(l.ProductVariantId, out var u) ? l with { BaseUnitName = u } : l)
                    .ToList();
            }

            var userIds = new[] { header.CreatedByUserId, header.PostedByUserId, header.CancelledByUserId }
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var userNames = await LoadUserNamesAsync(userIds, cancellationToken);

            return InventoryResult<StockTransferDetailResult>.Success(
                new StockTransferDetailResult(
                    header.Id,
                    header.TransferNumber,
                    header.FromWarehouseId,
                    header.FromCode,
                    header.FromName,
                    header.ToWarehouseId,
                    header.ToCode,
                    header.ToName,
                    header.TransferDate,
                    header.Status,
                    header.Notes,
                    header.CreatedAtUtc,
                    header.CreatedByUserId,
                    GetUserName(userNames, header.CreatedByUserId),
                    header.PostedAtUtc,
                    header.PostedByUserId,
                    GetUserName(userNames, header.PostedByUserId),
                    header.CancelledAtUtc,
                    header.CancelledByUserId,
                    GetUserName(userNames, header.CancelledByUserId),
                    lines));
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<StockTransferDetailResult>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure(nameof(GetStockTransferAsync), exception);
            return InventoryResult<StockTransferDetailResult>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult<Guid>> CreateStockTransferDraftAsync(
        CreateStockTransferInput input,
        string createdByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var warehouses = await _dbContext.Warehouses
                .AsNoTracking()
                .Where(w => w.Id == input.FromWarehouseId || w.Id == input.ToWarehouseId)
                .Select(w => new { w.Id, w.IsActive })
                .ToListAsync(cancellationToken);

            var fromWh = warehouses.SingleOrDefault(w => w.Id == input.FromWarehouseId);
            var toWh = warehouses.SingleOrDefault(w => w.Id == input.ToWarehouseId);
            if (fromWh is null || toWh is null)
            {
                return InventoryResult<Guid>.NotFound("WarehouseNotFound");
            }

            if (!fromWh.IsActive || !toWh.IsActive)
            {
                return InventoryResult<Guid>.Validation(
                    new InventoryError("WarehouseInactive", null, "Both source and destination warehouses must be active."));
            }

            var variantIds = input.Lines.Select(l => l.ProductVariantId).Distinct().ToList();
            var variants = await _dbContext.ProductVariants
                .AsNoTracking()
                .Where(v => variantIds.Contains(v.Id))
                .Select(v => new
                {
                    v.Id,
                    ProductId = EF.Property<Guid>(v, CatalogModelConstants.ProductIdColumn),
                    v.Sku
                })
                .ToDictionaryAsync(v => v.Id, cancellationToken);

            if (variants.Count != variantIds.Count)
            {
                return InventoryResult<Guid>.Validation(
                    new InventoryError("VariantNotFound", nameof(input.Lines), "One or more selected product variants were not found."));
            }

            var lines = input.Lines
                .Select(line =>
                {
                    var meta = variants[line.ProductVariantId];
                    return StockTransferLine.Create(
                        meta.ProductId,
                        meta.Id,
                        meta.Sku,
                        line.Quantity,
                        line.Notes);
                })
                .ToList();

            var transfer = StockTransfer.CreateDraft(
                input.FromWarehouseId,
                input.ToWarehouseId,
                input.TransferDate,
                input.Notes,
                operationTimestampUtc,
                createdByUserId,
                lines);

            _dbContext.StockTransfers.Add(transfer);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return InventoryResult<Guid>.Success(transfer.Id);
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return InventoryResult<Guid>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException or InvalidOperationException or ArgumentException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure(nameof(CreateStockTransferDraftAsync), exception);
            return InventoryResult<Guid>.Failure("InventoryPersistenceFailure");
        }
    }

    public async Task<InventoryResult> ExecuteStockTransferPostingAsync(
        Guid transferId,
        string postedByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync(nameof(ExecuteStockTransferPostingAsync), cancellationToken);
        if (transaction is null)
        {
            return InventoryResult.Failure("InventoryPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var transferLock = await AcquireTransferLockAsync(transaction, transferId, cancellationToken);
                if (transferLock.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return transferLock;
                }

                var transfer = await _dbContext.StockTransfers
                    .Include(t => t.Lines)
                    .SingleOrDefaultAsync(t => t.Id == transferId, cancellationToken);

                if (transfer is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.NotFound("StockTransferNotFound");
                }

                if (transfer.Status != StockTransferStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Conflict("StockTransferNotDraft");
                }

                var activeWarehouses = await _dbContext.Warehouses
                    .AsNoTracking()
                    .Where(w => w.Id == transfer.FromWarehouseId || w.Id == transfer.ToWarehouseId)
                    .Select(w => new { w.Id, w.IsActive })
                    .ToListAsync(cancellationToken);

                if (activeWarehouses.Count != 2 || activeWarehouses.Any(w => !w.IsActive))
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Validation(
                        new InventoryError("WarehouseInactive", null, "Both source and destination warehouses must be active to post a transfer."));
                }

                // Lock (WarehouseId, VariantId) pairs in strict global sorted order to prevent deadlocks on A->B / B->A transfers.
                var variantIds = transfer.Lines.Select(l => l.ProductVariantId).Distinct().ToList();
                var lockPairs = new[] { transfer.FromWarehouseId, transfer.ToWarehouseId }
                    .OrderBy(id => id)
                    .SelectMany(whId => OrderVariantLockIds(variantIds).Select(varId => (whId, varId)))
                    .ToList();

                foreach (var (whId, varId) in lockPairs)
                {
                    var lockResult = await AcquireVariantLocksAsync(transaction, whId, [varId], cancellationToken);
                    if (lockResult.Outcome != InventoryOutcome.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return lockResult;
                    }
                }

                var balances = await _dbContext.StockBalances
                    .Where(b => (b.WarehouseId == transfer.FromWarehouseId || b.WarehouseId == transfer.ToWarehouseId)
                        && variantIds.Contains(b.ProductVariantId))
                    .ToListAsync(cancellationToken);

                var balanceMap = balances.ToDictionary(b => (b.WarehouseId, b.ProductVariantId));
                var orderedLines = transfer.Lines.OrderBy(l => l.ProductVariantId).ToList();

                // Verify availability in source warehouse for all lines before mutating any balance.
                foreach (var line in orderedLines)
                {
                    var available = balanceMap.TryGetValue((transfer.FromWarehouseId, line.ProductVariantId), out var src)
                        ? src.QuantityOnHand
                        : 0m;
                    if (line.Quantity > available)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return InventoryResult.InsufficientStock(line.SkuSnapshot, line.Quantity, available);
                    }
                }

                var transferReason = $"Transfer {transfer.TransferNumber}";
                foreach (var line in orderedLines)
                {
                    var sourceBalance = balanceMap[(transfer.FromWarehouseId, line.ProductVariantId)];
                    var outCost = sourceBalance.ApplyDecreaseAtCurrentMwac(line.Quantity, operationTimestampUtc);

                    if (!balanceMap.TryGetValue((transfer.ToWarehouseId, line.ProductVariantId), out var destBalance))
                    {
                        destBalance = StockBalance.Create(
                            transfer.ToWarehouseId,
                            line.ProductId,
                            line.ProductVariantId,
                            operationTimestampUtc);
                        _dbContext.StockBalances.Add(destBalance);
                        balanceMap[(transfer.ToWarehouseId, line.ProductVariantId)] = destBalance;
                    }

                    var inCost = destBalance.ApplyIncreaseWithValue(line.Quantity, outCost.TotalCost, operationTimestampUtc);
                    line.ApplyPostedCost(outCost.UnitCostSnapshot, outCost.TotalCost);

                    _dbContext.StockMovements.Add(StockMovement.CreateTransferOut(
                        transfer.FromWarehouseId,
                        line.ProductId,
                        line.ProductVariantId,
                        line.SkuSnapshot,
                        line.Quantity,
                        outCost.BalanceAfter,
                        transfer.Id,
                        operationTimestampUtc,
                        postedByUserId,
                        transferReason,
                        line.Notes ?? transfer.Notes,
                        outCost));

                    _dbContext.StockMovements.Add(StockMovement.CreateTransferIn(
                        transfer.ToWarehouseId,
                        line.ProductId,
                        line.ProductVariantId,
                        line.SkuSnapshot,
                        line.Quantity,
                        inCost.BalanceAfter,
                        transfer.Id,
                        operationTimestampUtc,
                        postedByUserId,
                        transferReason,
                        line.Notes ?? transfer.Notes,
                        inCost));
                }

                transfer.Post(operationTimestampUtc, postedByUserId);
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
            catch (InsufficientStockException ex)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return InventoryResult.InsufficientStock(string.Empty, ex.RequestedQuantity, ex.AvailableQuantity);
            }
            catch (Exception exception) when (exception is DbException or DbUpdateException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure(nameof(ExecuteStockTransferPostingAsync), exception);
                return InventoryResult.Failure("InventoryPersistenceFailure");
            }
        }
    }

    public async Task<InventoryResult> CancelStockTransferAsync(
        Guid transferId,
        string cancelledByUserId,
        DateTimeOffset operationTimestampUtc,
        CancellationToken cancellationToken)
    {
        var transaction = await TryBeginTransactionAsync(nameof(CancelStockTransferAsync), cancellationToken);
        if (transaction is null)
        {
            return InventoryResult.Failure("InventoryPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var transferLock = await AcquireTransferLockAsync(transaction, transferId, cancellationToken);
                if (transferLock.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return transferLock;
                }

                var transfer = await _dbContext.StockTransfers
                    .SingleOrDefaultAsync(t => t.Id == transferId, cancellationToken);

                if (transfer is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.NotFound("StockTransferNotFound");
                }

                if (transfer.Status != StockTransferStatus.Draft)
                {
                    await RollbackSafelyAsync(transaction);
                    return InventoryResult.Conflict("StockTransferNotDraft");
                }

                transfer.Cancel(operationTimestampUtc, cancelledByUserId);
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
            catch (Exception exception) when (exception is DbException or DbUpdateException or InvalidOperationException or ArgumentException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure(nameof(CancelStockTransferAsync), exception);
                return InventoryResult.Failure("InventoryPersistenceFailure");
            }
        }
    }

    private async Task<InventoryResult> AcquireTransferLockAsync(
        IDbContextTransaction transaction,
        Guid transferId,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
            || transaction.GetDbTransaction() is not SqlTransaction sqlTransaction)
        {
            return InventoryResult.Failure("LockFailed", "SQL Server transaction is required for stock transfer locking.");
        }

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
        command.Parameters.Add(new SqlParameter("@resource", $"ClothingStoreERP:Inventory:Transfer:{transferId:N}"));
        command.Parameters.Add(new SqlParameter("@lockTimeout", AppLockTimeoutMs));

        var rawResult = await command.ExecuteScalarAsync(cancellationToken);
        return MapAppLockResult(rawResult);
    }

    internal static string BuildStocktakeSessionLockResource(Guid sessionId) =>
        $"ClothingStoreERP:Inventory:Stocktake:{sessionId:N}";

    internal static string BuildVariantBalanceLockResource(Guid warehouseId, Guid variantId) =>
        $"ClothingStoreERP:Inventory:Balance:{warehouseId:N}:{variantId:N}";

    internal static IReadOnlyList<Guid> OrderVariantLockIds(IEnumerable<Guid> variantIds) =>
        variantIds.Distinct().OrderBy(id => id).ToList();

    private async Task<InventoryResult> AcquireStocktakeSessionLockAsync(
        IDbContextTransaction transaction,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
            || transaction.GetDbTransaction() is not SqlTransaction sqlTransaction)
        {
            return InventoryResult.Failure("LockFailed", "SQL Server transaction is required for stocktake session locking.");
        }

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
        command.Parameters.Add(new SqlParameter("@resource", BuildStocktakeSessionLockResource(sessionId)));
        command.Parameters.Add(new SqlParameter("@lockTimeout", AppLockTimeoutMs));

        var rawResult = await command.ExecuteScalarAsync(cancellationToken);
        var mapped = MapAppLockResult(rawResult);
        if (mapped.Outcome != InventoryOutcome.Succeeded)
        {
            _logger.LogWarning(
                "Stocktake session lock acquisition failed for session {SessionId} with outcome {Outcome}.",
                sessionId,
                mapped.Outcome);
        }

        return mapped;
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

        var orderedIds = OrderVariantLockIds(variantIds);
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
            command.Parameters.Add(new SqlParameter("@resource", BuildVariantBalanceLockResource(warehouseId, variantId)));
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

    private async Task<AccountingSettings?> GetInventoryAccountingSettingsAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.AccountingSettings
            .AsNoTracking()
            .Where(s => s.Id == AccountingSettings.SingletonId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    internal static InventoryResult? ValidatePositiveTotalValueWhenActive(
        bool isInventoryIntegrationActive,
        decimal totalValue,
        string fieldName,
        string? sku = null)
    {
        _ = isInventoryIntegrationActive;

        if (totalValue < 0m)
        {
            return InventoryResult.Validation(new InventoryError(
                "InvalidTotalValue",
                fieldName,
                "Total value cannot be negative.",
                sku));
        }

        // Approved V1 zero-cost inventory policy (superseding DEC-09-02 Option B):
        // TotalValue == 0.00 is valid regardless of IsInventoryIntegrationActive.
        return null;
    }

    internal static InventoryResult? ValidateInventoryOpeningBalanceOwnership(
        DateOnly entryDate,
        AccountingSettings settings)
    {
        _ = entryDate;

        if (!settings.CutoverDate.HasValue)
        {
            return InventoryResult.Conflict(
                "CutoverDateNotConfigured",
                null,
                "Accounting cutover date must be configured before processing inventory opening balances.");
        }

        // Always-on unified integration: Inventory Opening Balance owns both the Inventory Ledger
        // and its GL entry (Dr INVENTORY / Cr OPENING_BALANCE_EQUITY). Duplicate SKUs are blocked separately
        // by OpeningBalanceExists.
        return null;
    }

    internal static InventoryResult MapPostingFailure(PostingResult postingResult)
    {
        if (postingResult.Outcome == PostingOutcome.Cancelled)
        {
            return InventoryResult.Cancelled();
        }

        var errors = (postingResult.Errors ?? [])
            .Select(e => new InventoryError(e.Code, e.Field, e.Message))
            .ToArray();

        return postingResult.Outcome switch
        {
            PostingOutcome.ValidationFailed => InventoryResult.Validation(errors),
            PostingOutcome.NotFound => new InventoryResult(InventoryOutcome.NotFound, errors),
            PostingOutcome.PeriodClosed or
            PostingOutcome.BeforeCutoverDate or
            PostingOutcome.DuplicatePosting or
            PostingOutcome.AccountMappingMissing or
            PostingOutcome.AccountInactiveOrNonPostable or
            PostingOutcome.AlreadyReversed or
            PostingOutcome.Conflict => new InventoryResult(InventoryOutcome.Conflict, errors),
            _ => new InventoryResult(InventoryOutcome.Failure, errors)
        };
    }

    private static InventoryResult<T> MapPostingFailure<T>(PostingResult postingResult)
    {
        var nonGeneric = MapPostingFailure(postingResult);
        return MapNonSuccessResult<T>(nonGeneric);
    }

    private void LogPersistenceFailure(string operation, Exception exception)
    {
        _logger.LogError(
            "Inventory persistence operation {Operation} failed with {ExceptionType}.",
            operation,
            exception.GetType().FullName);
    }

    private async Task<Dictionary<Guid, string>> LoadBaseUnitNamesAsync(
        IEnumerable<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        var ids = variantIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var rows = await (
            from vu in _dbContext.ProductVariantUnits.AsNoTracking()
            join u in _dbContext.UnitsOfMeasure.AsNoTracking() on vu.UnitOfMeasureId equals u.Id
            where ids.Contains(vu.ProductVariantId) && vu.IsBaseUnit
            select new { vu.ProductVariantId, u.Name })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.ProductVariantId)
            .ToDictionary(g => g.Key, g => g.First().Name);
    }

    private sealed record VariantMetadata(
        Guid VariantId,
        Guid ProductId,
        string Sku,
        bool ProductIsActive,
        bool VariantIsActive);
}
