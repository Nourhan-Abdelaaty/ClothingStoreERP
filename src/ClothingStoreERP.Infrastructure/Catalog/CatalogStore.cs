using System.Data.Common;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Catalog;

internal sealed class CatalogStore : ICatalogStore
{
    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<CatalogStore> _logger;

    public CatalogStore(ApplicationDbContext dbContext, ILogger<CatalogStore> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<bool> SkuExistsAsync(string sku, Guid? excludingVariantId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sku);

        var normalizedKey = sku.Trim().ToUpperInvariant();
        var query = _dbContext.ProductVariants.AsNoTracking();
        if (excludingVariantId.HasValue)
        {
            var excludedId = excludingVariantId.Value;
            query = query.Where(variant => variant.Id != excludedId);
        }

        return await query.AnyAsync(
            variant => EF.Property<string>(variant, CatalogModelConstants.NormalizedSkuColumn) == normalizedKey,
            cancellationToken);
    }

    public async Task<bool> BarcodeExistsAsync(string barcode, Guid? excludingVariantId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(barcode);

        var query = _dbContext.ProductVariants.AsNoTracking();
        if (excludingVariantId.HasValue)
        {
            var excludedId = excludingVariantId.Value;
            query = query.Where(variant => variant.Id != excludedId);
        }

        return await query.AnyAsync(
            variant => variant.Barcode != null && variant.Barcode == barcode,
            cancellationToken);
    }

    public async Task<bool> VariantUnitBarcodeExistsAsync(string barcode, Guid? excludingVariantUnitId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(barcode);

        var query = _dbContext.ProductVariantUnits.AsNoTracking();
        if (excludingVariantUnitId.HasValue)
        {
            var excludedId = excludingVariantUnitId.Value;
            query = query.Where(unit => unit.Id != excludedId);
        }

        return await query.AnyAsync(
            unit => unit.Barcode != null && unit.Barcode == barcode,
            cancellationToken);
    }

    public async Task<bool> UnitOfMeasureNameExistsAsync(string name, Guid? excludingUnitId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var normalizedKey = name.Trim().ToUpperInvariant();
        var query = _dbContext.UnitsOfMeasure.AsNoTracking();
        if (excludingUnitId.HasValue)
        {
            var excludedId = excludingUnitId.Value;
            query = query.Where(unit => unit.Id != excludedId);
        }

        return await query.AnyAsync(
            unit => EF.Property<string>(unit, CatalogModelConstants.NormalizedNameColumn) == normalizedKey,
            cancellationToken);
    }

    public async Task<bool> ProductVariantUnitExistsAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken)
    {
        return await _dbContext.ProductVariantUnits
            .AsNoTracking()
            .AnyAsync(unit => unit.ProductVariantId == productVariantId && unit.UnitOfMeasureId == unitOfMeasureId, cancellationToken);
    }

    public async Task<bool> IsUnitOfMeasureUsedAsync(Guid unitOfMeasureId, CancellationToken cancellationToken)
    {
        if (await _dbContext.ProductVariantUnits.AsNoTracking()
            .AnyAsync(u => u.UnitOfMeasureId == unitOfMeasureId, cancellationToken))
        {
            return true;
        }

        if (await _dbContext.SalesInvoiceLines.AsNoTracking()
            .AnyAsync(l => l.UnitOfMeasureId == unitOfMeasureId, cancellationToken))
        {
            return true;
        }

        if (await _dbContext.PurchaseInvoiceLines.AsNoTracking()
            .AnyAsync(l => l.UnitOfMeasureId == unitOfMeasureId, cancellationToken))
        {
            return true;
        }

        if (await _dbContext.SalesReturnLines.AsNoTracking()
            .AnyAsync(l => l.UnitOfMeasureId == unitOfMeasureId, cancellationToken))
        {
            return true;
        }

        return await _dbContext.PurchaseReturnLines.AsNoTracking()
            .AnyAsync(l => l.UnitOfMeasureId == unitOfMeasureId, cancellationToken);
    }

    public async Task<bool> IsUnitOfMeasureUsedWithFractionsAsync(Guid unitOfMeasureId, CancellationToken cancellationToken)
    {
        if (await _dbContext.SalesInvoiceLines.AsNoTracking()
            .AnyAsync(l => l.UnitOfMeasureId == unitOfMeasureId && l.Quantity != Math.Floor(l.Quantity), cancellationToken))
        {
            return true;
        }

        if (await _dbContext.PurchaseInvoiceLines.AsNoTracking()
            .AnyAsync(l => l.UnitOfMeasureId == unitOfMeasureId
                && (l.Quantity != Math.Floor(l.Quantity)
                    || l.AcceptedQuantity != Math.Floor(l.AcceptedQuantity)
                    || l.RejectedQuantity != Math.Floor(l.RejectedQuantity)), cancellationToken))
        {
            return true;
        }

        if (await _dbContext.SalesReturnLines.AsNoTracking()
            .AnyAsync(l => l.UnitOfMeasureId == unitOfMeasureId && l.Quantity != Math.Floor(l.Quantity), cancellationToken))
        {
            return true;
        }

        return await _dbContext.PurchaseReturnLines.AsNoTracking()
            .AnyAsync(l => l.UnitOfMeasureId == unitOfMeasureId && l.ReturnQuantity != Math.Floor(l.ReturnQuantity), cancellationToken);
    }

    public async Task<CatalogResult> DeleteUnitOfMeasureAsync(UnitOfMeasure unitOfMeasure, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unitOfMeasure);

        try
        {
            _dbContext.UnitsOfMeasure.Remove(unitOfMeasure);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogResult.Success();
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
        catch (DbUpdateException exception)
        {
            return MapDbUpdateException("DeleteUnitOfMeasure", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("DeleteUnitOfMeasure", exception);
            return CatalogResult.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<bool> IsVariantUnitUsedInTransactionsAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken)
    {
        var usedInSales = await _dbContext.SalesInvoiceLines
            .AsNoTracking()
            .AnyAsync(line => line.ProductVariantId == productVariantId && line.UnitOfMeasureId == unitOfMeasureId, cancellationToken);
        if (usedInSales)
        {
            return true;
        }

        var usedInPurchases = await _dbContext.PurchaseInvoiceLines
            .AsNoTracking()
            .AnyAsync(line => line.ProductVariantId == productVariantId && line.UnitOfMeasureId == unitOfMeasureId, cancellationToken);
        if (usedInPurchases)
        {
            return true;
        }

        var usedInSalesReturns = await _dbContext.SalesReturnLines
            .AsNoTracking()
            .AnyAsync(line => line.ProductVariantId == productVariantId && line.UnitOfMeasureId == unitOfMeasureId, cancellationToken);
        if (usedInSalesReturns)
        {
            return true;
        }

        return await _dbContext.PurchaseReturnLines
            .AsNoTracking()
            .AnyAsync(line => line.ProductVariantId == productVariantId && line.UnitOfMeasureId == unitOfMeasureId, cancellationToken);
    }

    public async Task<UnitOfMeasure?> GetUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken)
    {
        return await _dbContext.UnitsOfMeasure
            .SingleOrDefaultAsync(unit => unit.Id == unitOfMeasureId, cancellationToken);
    }

    public async Task<ProductVariantUnit?> GetVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken)
    {
        return await _dbContext.ProductVariantUnits
            .SingleOrDefaultAsync(unit => unit.Id == variantUnitId, cancellationToken);
    }

    public async Task<ProductVariantUnit?> GetVariantUnitByVariantAndUnitAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken)
    {
        return await _dbContext.ProductVariantUnits
            .AsNoTracking()
            .SingleOrDefaultAsync(unit => unit.ProductVariantId == productVariantId && unit.UnitOfMeasureId == unitOfMeasureId, cancellationToken);
    }

    public async Task<IReadOnlyList<ProductVariantUnit>> GetVariantUnitsForUpdateAsync(Guid productVariantId, CancellationToken cancellationToken)
    {
        return await _dbContext.ProductVariantUnits
            .Where(unit => unit.ProductVariantId == productVariantId)
            .ToListAsync(cancellationToken);
    }

    public async Task<CatalogResult<IReadOnlyList<UnitOfMeasureResult>>> ListUnitsOfMeasureAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        try
        {
            var query = _dbContext.UnitsOfMeasure.AsNoTracking();
            if (!includeInactive)
            {
                query = query.Where(unit => unit.IsActive);
            }

            var units = await query
                .OrderBy(unit => unit.Name)
                .Select(unit => new UnitOfMeasureResult(
                    unit.Id,
                    unit.Name,
                    unit.Symbol,
                    unit.AllowFractions,
                    unit.IsActive))
                .ToListAsync(cancellationToken);

            return CatalogResult<IReadOnlyList<UnitOfMeasureResult>>.Success(units);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<UnitOfMeasureResult>>(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("ListUnitsOfMeasure", exception);
            return CatalogResult<IReadOnlyList<UnitOfMeasureResult>>.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsAsync(Guid productVariantId, bool includeInactive, CancellationToken cancellationToken)
    {
        try
        {
            var query = from vu in _dbContext.ProductVariantUnits.AsNoTracking()
                        join u in _dbContext.UnitsOfMeasure.AsNoTracking() on vu.UnitOfMeasureId equals u.Id
                        where vu.ProductVariantId == productVariantId
                        select new { vu, u };

            if (!includeInactive)
            {
                query = query.Where(x => x.vu.IsActive);
            }

            var items = await query
                .OrderByDescending(x => x.vu.IsBaseUnit)
                .ThenBy(x => x.vu.ConversionFactor)
                .ThenBy(x => x.u.Name)
                .Select(x => new ProductVariantUnitResult(
                    x.vu.Id,
                    x.vu.ProductVariantId,
                    x.vu.UnitOfMeasureId,
                    x.u.Name,
                    x.u.Symbol,
                    x.u.AllowFractions,
                    x.vu.ConversionFactor,
                    x.vu.SellingPrice,
                    x.vu.Barcode,
                    x.vu.IsBaseUnit,
                    x.vu.IsDefaultSalesUnit,
                    x.vu.IsDefaultPurchaseUnit,
                    x.vu.IsActive))
                .ToListAsync(cancellationToken);

            return CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success(items);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<ProductVariantUnitResult>>(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("ListVariantUnits", exception);
            return CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsBatchAsync(IReadOnlyCollection<Guid> productVariantIds, bool includeInactive, CancellationToken cancellationToken)
    {
        if (productVariantIds.Count == 0)
        {
            return CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success([]);
        }

        try
        {
            var query = from vu in _dbContext.ProductVariantUnits.AsNoTracking()
                        join u in _dbContext.UnitsOfMeasure.AsNoTracking() on vu.UnitOfMeasureId equals u.Id
                        where productVariantIds.Contains(vu.ProductVariantId)
                        select new { vu, u };

            if (!includeInactive)
            {
                query = query.Where(x => x.vu.IsActive);
            }

            var items = await query
                .OrderByDescending(x => x.vu.IsBaseUnit)
                .ThenBy(x => x.vu.ConversionFactor)
                .ThenBy(x => x.u.Name)
                .Select(x => new ProductVariantUnitResult(
                    x.vu.Id,
                    x.vu.ProductVariantId,
                    x.vu.UnitOfMeasureId,
                    x.u.Name,
                    x.u.Symbol,
                    x.u.AllowFractions,
                    x.vu.ConversionFactor,
                    x.vu.SellingPrice,
                    x.vu.Barcode,
                    x.vu.IsBaseUnit,
                    x.vu.IsDefaultSalesUnit,
                    x.vu.IsDefaultPurchaseUnit,
                    x.vu.IsActive))
                .ToListAsync(cancellationToken);

            return CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success(items);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<ProductVariantUnitResult>>(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("ListVariantUnitsBatch", exception);
            return CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<CatalogResult> SaveUnitOfMeasureAsync(UnitOfMeasure unitOfMeasure, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unitOfMeasure);

        try
        {
            var entry = _dbContext.Entry(unitOfMeasure);
            if (entry.State == EntityState.Detached)
            {
                _dbContext.UnitsOfMeasure.Add(unitOfMeasure);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogResult.Success();
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
        catch (DbUpdateException exception)
        {
            return MapDbUpdateException("SaveUnitOfMeasure", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SaveUnitOfMeasure", exception);
            return CatalogResult.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<CatalogResult> SaveVariantUnitAsync(ProductVariantUnit variantUnit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(variantUnit);

        try
        {
            var entry = _dbContext.Entry(variantUnit);
            if (entry.State == EntityState.Detached)
            {
                _dbContext.ProductVariantUnits.Add(variantUnit);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogResult.Success();
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
        catch (DbUpdateException exception)
        {
            return MapDbUpdateException("SaveVariantUnit", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SaveVariantUnit", exception);
            return CatalogResult.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<CatalogResult> SaveVariantUnitWithDefaultsAsync(
        ProductVariantUnit variantUnit,
        IReadOnlyList<ProductVariantUnit> unitsToUpdate,
        ProductVariant? baseVariantToSync,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(variantUnit);
        ArgumentNullException.ThrowIfNull(unitsToUpdate);

        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SaveVariantUnitWithDefaults.BeginTransaction", exception);
            return CatalogResult.Failure("CatalogPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(variantUnit.Barcode))
                {
                    var trimmedBarcode = variantUnit.Barcode.Trim();
                    var lockResult = await AcquireBarcodeLocksAsync(transaction, [trimmedBarcode], cancellationToken);
                    if (lockResult.Outcome != CatalogOutcome.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return lockResult;
                    }

                    if (await BarcodeExistsAsync(trimmedBarcode, null, cancellationToken)
                        || await VariantUnitBarcodeExistsAsync(trimmedBarcode, variantUnit.Id, cancellationToken))
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return CatalogResult.Conflict("BarcodeConflict", "Barcode", "The Barcode is already assigned.");
                    }
                }

                var entry = _dbContext.Entry(variantUnit);
                if (entry.State == EntityState.Detached)
                {
                    _dbContext.ProductVariantUnits.Add(variantUnit);
                }

                foreach (var other in unitsToUpdate)
                {
                    if (_dbContext.Entry(other).State == EntityState.Detached)
                    {
                        _dbContext.ProductVariantUnits.Attach(other);
                        _dbContext.Entry(other).State = EntityState.Modified;
                    }
                }

                if (baseVariantToSync is not null && _dbContext.Entry(baseVariantToSync).State == EntityState.Detached)
                {
                    _dbContext.ProductVariants.Attach(baseVariantToSync);
                    _dbContext.Entry(baseVariantToSync).Property(v => v.SellingPrice).IsModified = true;
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return CatalogResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return new CatalogResult(CatalogOutcome.Cancelled);
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("SaveVariantUnitWithDefaults", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("SaveVariantUnitWithDefaults", exception);
                return CatalogResult.Failure("CatalogPersistenceFailure");
            }
        }
    }

    public async Task<CatalogResult> DeleteVariantUnitAsync(ProductVariantUnit variantUnit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(variantUnit);

        try
        {
            _dbContext.ProductVariantUnits.Remove(variantUnit);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogResult.Success();
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
        catch (DbUpdateException exception)
        {
            return MapDbUpdateException("DeleteVariantUnit", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("DeleteVariantUnit", exception);
            return CatalogResult.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<bool> CategoryNameExistsAsync(string name, Guid? parentCategoryId, Guid? excludingCategoryId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var normalizedKey = name.Trim().ToUpperInvariant();
        var query = _dbContext.Categories
            .AsNoTracking()
            .Where(category => !category.IsDeleted
                && EF.Property<Guid?>(category, CatalogModelConstants.ParentCategoryIdColumn) == parentCategoryId);
        if (excludingCategoryId.HasValue)
        {
            var excludedId = excludingCategoryId.Value;
            query = query.Where(category => category.Id != excludedId);
        }

        return await query.AnyAsync(
            category => EF.Property<string>(category, CatalogModelConstants.NormalizedNameColumn) == normalizedKey,
            cancellationToken);
    }

    public async Task<bool> BrandNameExistsAsync(string name, Guid? excludingBrandId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var normalizedKey = name.Trim().ToUpperInvariant();
        var query = _dbContext.Brands
            .AsNoTracking()
            .Where(brand => !brand.IsDeleted);
        if (excludingBrandId.HasValue)
        {
            var excludedId = excludingBrandId.Value;
            query = query.Where(brand => brand.Id != excludedId);
        }

        return await query.AnyAsync(
            brand => EF.Property<string>(brand, CatalogModelConstants.NormalizedNameColumn) == normalizedKey,
            cancellationToken);
    }

    public async Task<bool> CategoryHasProductsAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        return await _dbContext.Products
            .AsNoTracking()
            .AnyAsync(
                product => EF.Property<Guid>(product, CatalogModelConstants.CategoryIdProperty) == categoryId,
                cancellationToken);
    }

    public async Task<bool> CategoryHasSubcategoriesAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        return await _dbContext.Categories
            .AsNoTracking()
            .AnyAsync(
                category => !category.IsDeleted
                    && EF.Property<Guid?>(category, CatalogModelConstants.ParentCategoryIdColumn) == categoryId,
                cancellationToken);
    }

    public async Task<bool> BrandHasProductsAsync(Guid brandId, CancellationToken cancellationToken)
    {
        return await _dbContext.Products
            .AsNoTracking()
            .AnyAsync(
                product => EF.Property<Guid?>(product, CatalogModelConstants.BrandIdProperty) == brandId,
                cancellationToken);
    }

    public async Task<bool> ProductNameExistsAsync(string name, Guid categoryId, Guid? brandId, Guid? excludingProductId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var normalizedKey = name.Trim().ToUpperInvariant();
        var query = _dbContext.Products.AsNoTracking()
            .Where(product => EF.Property<Guid>(product, CatalogModelConstants.CategoryIdProperty) == categoryId
                && EF.Property<Guid?>(product, CatalogModelConstants.BrandIdProperty) == brandId);
        if (excludingProductId.HasValue)
        {
            var excludedId = excludingProductId.Value;
            query = query.Where(product => product.Id != excludedId);
        }

        return await query.AnyAsync(
            product => product.Name.Trim().ToUpper() == normalizedKey,
            cancellationToken);
    }

    public async Task<CatalogProductMatchResult?> FindProductByNameAsync(string name, Guid categoryId, Guid? brandId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var normalizedKey = name.Trim().ToUpperInvariant();
        var match = await _dbContext.Products
            .AsNoTracking()
            .Where(product => product.Name.Trim().ToUpper() == normalizedKey
                && EF.Property<Guid>(product, CatalogModelConstants.CategoryIdProperty) == categoryId
                && EF.Property<Guid?>(product, CatalogModelConstants.BrandIdProperty) == brandId)
            .OrderBy(product => product.Id)
            .Select(product => new
            {
                product.Id,
                product.Name,
                CategoryId = EF.Property<Guid>(product, CatalogModelConstants.CategoryIdProperty),
                CategoryName = product.Category.Name,
                BrandId = EF.Property<Guid?>(product, CatalogModelConstants.BrandIdProperty),
                BrandName = product.Brand != null ? product.Brand.Name : null
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (match is null)
        {
            return null;
        }

        var categoryNodes = await CategoryHierarchyQueries.LoadActiveNodesAsync(_dbContext, cancellationToken);
        var pathLookup = CategoryHierarchy.BuildPathLookup(categoryNodes);
        var categoryDisplayPath = pathLookup.GetValueOrDefault(match.CategoryId, match.CategoryName);

        return new CatalogProductMatchResult(
            match.Id,
            match.Name,
            match.CategoryId,
            categoryDisplayPath,
            match.BrandId,
            match.BrandName);
    }

    private static string BuildProductIdentityLockKey(string name, Guid categoryId, Guid? brandId) =>
        $"Catalog:ProductKey:{name.Trim().ToUpperInvariant()}:{categoryId:N}:{brandId?.ToString("N") ?? "none"}";

    public async Task<Category?> GetCategoryAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        return await _dbContext.Categories
            .Include(category => category.Parent)
            .SingleOrDefaultAsync(category => category.Id == categoryId && !category.IsDeleted, cancellationToken);
    }

    public async Task<Brand?> GetBrandAsync(Guid brandId, CancellationToken cancellationToken)
    {
        return await _dbContext.Brands
            .SingleOrDefaultAsync(brand => brand.Id == brandId && !brand.IsDeleted, cancellationToken);
    }

    public async Task<Product?> GetProductAsync(Guid productId, CancellationToken cancellationToken)
    {
        return await _dbContext.Products
            .Include(product => product.Category)
            .Include(product => product.Brand)
            .Include(product => product.Variants)
            .SingleOrDefaultAsync(product => product.Id == productId, cancellationToken);
    }

    public async Task<ProductVariant?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken)
    {
        return await _dbContext.ProductVariants
            .Include(variant => variant.Product)
            .SingleOrDefaultAsync(variant => variant.Id == variantId, cancellationToken);
    }

    public async Task<CatalogResult<CatalogProductResult>> GetProductDetailsAsync(Guid productId, CancellationToken cancellationToken)
    {
        try
        {
            var product = await _dbContext.Products
                .AsNoTracking()
                .Where(candidate => candidate.Id == productId)
                .Select(candidate => new CatalogProductResult(
                    candidate.Id,
                    candidate.Name,
                    candidate.Description,
                    EF.Property<Guid>(candidate, CatalogModelConstants.CategoryIdProperty),
                    candidate.Category.Name,
                    EF.Property<Guid?>(candidate, CatalogModelConstants.BrandIdProperty),
                    candidate.Brand != null ? candidate.Brand.Name : null,
                    candidate.IsActive,
                    candidate.Variants
                        .OrderBy(variant => variant.Sku)
                        .Select(variant => new CatalogVariantResult(
                            variant.Id,
                            variant.Sku,
                            variant.SellingPrice,
                            variant.Barcode,
                            variant.Size,
                            variant.Color,
                            variant.IsActive,
                            variant.DefaultPurchasePrice,
                            variant.ImagePath))
                        .ToList(),
                    null,
                    candidate.ImagePath))
                .SingleOrDefaultAsync(cancellationToken);

            if (product is null)
            {
                return CatalogResult<CatalogProductResult>.NotFound("ProductNotFound");
            }

            var categoryNodes = await CategoryHierarchyQueries.LoadActiveNodesAsync(_dbContext, cancellationToken);
            var pathLookup = CategoryHierarchy.BuildPathLookup(categoryNodes);
            var stockByVariant = await LoadStockSummaryByVariantIdsAsync(
                product.Variants.Select(v => v.Id).ToList(),
                cancellationToken);

            var enrichedVariants = product.Variants
                .Select(v =>
                {
                    if (stockByVariant.TryGetValue(v.Id, out var stock))
                    {
                        return v with
                        {
                            QuantityOnHand = stock.Quantity,
                            CurrentUnitCost = stock.CurrentUnitCost
                        };
                    }

                    return v with
                    {
                        QuantityOnHand = 0m,
                        CurrentUnitCost = null
                    };
                })
                .ToList();

            var enriched = product with
            {
                CategoryPath = pathLookup.GetValueOrDefault(product.CategoryId, product.CategoryName),
                Variants = enrichedVariants,
                TotalQuantityOnHand = enrichedVariants.Sum(v => v.QuantityOnHand ?? 0m)
            };

            return CatalogResult<CatalogProductResult>.Success(enriched);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<CatalogProductResult>(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetProductDetails", exception);
            return CatalogResult<CatalogProductResult>.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<CatalogResult<CatalogVariantDetailResult>> GetVariantDetailsAsync(Guid productId, Guid variantId, CancellationToken cancellationToken)
    {
        try
        {
            var variant = await _dbContext.ProductVariants
                .AsNoTracking()
                .Where(candidate => candidate.Id == variantId
                    && EF.Property<Guid>(candidate, CatalogModelConstants.ProductIdColumn) == productId)
                .Select(candidate => new CatalogVariantDetailResult(
                    candidate.Id,
                    candidate.Product!.Id,
                    candidate.Product.Name,
                    candidate.Product.IsActive,
                    candidate.Sku,
                    candidate.SellingPrice,
                    candidate.Barcode,
                    candidate.Size,
                    candidate.Color,
                    candidate.IsActive,
                    candidate.DefaultPurchasePrice,
                    candidate.ImagePath,
                    candidate.Product.ImagePath))
                .SingleOrDefaultAsync(cancellationToken);

            if (variant is not null)
            {
                var stockByVariant = await LoadStockSummaryByVariantIdsAsync([variant.Id], cancellationToken);
                var enriched = stockByVariant.TryGetValue(variant.Id, out var stock)
                    ? variant with { QuantityOnHand = stock.Quantity, CurrentUnitCost = stock.CurrentUnitCost }
                    : variant with { QuantityOnHand = 0m, CurrentUnitCost = null };
                return CatalogResult<CatalogVariantDetailResult>.Success(enriched);
            }

            var productExists = await _dbContext.Products
                .AsNoTracking()
                .AnyAsync(candidate => candidate.Id == productId, cancellationToken);

            return CatalogResult<CatalogVariantDetailResult>.NotFound(productExists ? "VariantNotFound" : "ProductNotFound");
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<CatalogVariantDetailResult>(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("GetVariantDetails", exception);
            return CatalogResult<CatalogVariantDetailResult>.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<CatalogResult<IReadOnlyList<CatalogCategoryResult>>> ListCategoriesAsync(CancellationToken cancellationToken)
    {
        try
        {
            var categories = await _dbContext.Categories
                .AsNoTracking()
                .Where(category => !category.IsDeleted)
                .OrderBy(category => category.Name)
                .Select(category => new CatalogCategoryResult(
                    category.Id,
                    category.Name,
                    EF.Property<Guid?>(category, CatalogModelConstants.ParentCategoryIdColumn),
                    category.Parent != null ? category.Parent.Name : null))
                .ToListAsync(cancellationToken);

            var enriched = CategoryHierarchy.WithPathsAndHierarchy(categories);
            return CatalogResult<IReadOnlyList<CatalogCategoryResult>>.Success(enriched);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<CatalogCategoryResult>>(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("ListCategories", exception);
            return CatalogResult<IReadOnlyList<CatalogCategoryResult>>.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<CatalogResult<IReadOnlyList<CatalogBrandResult>>> ListBrandsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var brands = await _dbContext.Brands
                .AsNoTracking()
                .Where(brand => !brand.IsDeleted)
                .OrderBy(brand => brand.Name)
                .Select(brand => new CatalogBrandResult(brand.Id, brand.Name))
                .ToListAsync(cancellationToken);

            return CatalogResult<IReadOnlyList<CatalogBrandResult>>.Success(brands);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<CatalogBrandResult>>(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("ListBrands", exception);
            return CatalogResult<IReadOnlyList<CatalogBrandResult>>.Failure("CatalogPersistenceFailure");
        }
    }

    public Task<CatalogResult> CreateProductAsync(Product product, CancellationToken cancellationToken) =>
        CreateProductAsync(product, [], cancellationToken);

    public async Task<CatalogResult> CreateProductAsync(
        Product product,
        IReadOnlyList<ProductVariantUnit> baseUnits,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(baseUnits);

        if (product.Variants.Count == 0)
        {
            return CatalogResult.Validation(new CatalogError(
                "Required",
                nameof(product.Variants),
                "A Product requires at least one initial Variant."));
        }

        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("CreateProduct.BeginTransaction", exception);
            return CatalogResult.Failure("CatalogPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var nameLock = await AcquireResourceLocksAsync(
                    transaction,
                    [BuildProductIdentityLockKey(product.Name, product.CategoryId, product.BrandId)],
                    cancellationToken);
                if (nameLock.Outcome != CatalogOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return nameLock;
                }

                if (await ProductNameExistsAsync(product.Name, product.CategoryId, product.BrandId, null, cancellationToken))
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return CatalogResult.Conflict("ProductNameConflict", "Name", "A Product with the same Name, Category, and Brand already exists.");
                }

                var barcodesToCheck = product.Variants
                    .Where(v => !string.IsNullOrWhiteSpace(v.Barcode))
                    .Select(v => (VariantId: (Guid?)v.Id, Barcode: v.Barcode!.Trim()))
                    .ToList();

                if (barcodesToCheck.Count > 0)
                {
                    var lockResult = await AcquireBarcodeLocksAsync(
                        transaction,
                        barcodesToCheck.Select(x => x.Barcode),
                        cancellationToken);
                    if (lockResult.Outcome != CatalogOutcome.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return lockResult;
                    }

                    foreach (var item in barcodesToCheck)
                    {
                        if (await VariantUnitBarcodeExistsAsync(item.Barcode, null, cancellationToken)
                            || await BarcodeExistsAsync(item.Barcode, item.VariantId, cancellationToken))
                        {
                            await RollbackSafelyAsync(transaction);
                            _dbContext.ChangeTracker.Clear();
                            return CatalogResult.Conflict("BarcodeConflict", "Barcode", "The Barcode is already assigned to another Variant or unit.");
                        }
                    }
                }

                _dbContext.Products.Add(product);
                if (baseUnits.Count > 0)
                {
                    _dbContext.ProductVariantUnits.AddRange(baseUnits);
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return CatalogResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return new CatalogResult(CatalogOutcome.Cancelled);
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("CreateProduct", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("CreateProduct", exception);
                return CatalogResult.Failure("CatalogPersistenceFailure");
            }
        }
    }

    public async Task<CatalogResult> AddVariantWithBaseUnitAsync(
        Product product,
        ProductVariantUnit baseUnit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(baseUnit);

        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("AddVariantWithBaseUnit.BeginTransaction", exception);
            return CatalogResult.Failure("CatalogPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var addedVariants = product.Variants
                    .Where(v => _dbContext.Entry(v).State == EntityState.Detached || _dbContext.Entry(v).State == EntityState.Added)
                    .ToList();

                var barcodeValidation = await LockAndValidateVariantBarcodesAsync(transaction, addedVariants, cancellationToken);
                if (barcodeValidation.Outcome != CatalogOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return barcodeValidation;
                }

                if (_dbContext.Entry(product).State == EntityState.Detached)
                {
                    _dbContext.Products.Add(product);
                }
                else
                {
                    foreach (var variant in product.Variants)
                    {
                        if (_dbContext.Entry(variant).State == EntityState.Detached)
                        {
                            _dbContext.ProductVariants.Add(variant);
                        }
                    }
                }

                if (_dbContext.Entry(baseUnit).State == EntityState.Detached)
                {
                    _dbContext.ProductVariantUnits.Add(baseUnit);
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return CatalogResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return new CatalogResult(CatalogOutcome.Cancelled);
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("AddVariantWithBaseUnit", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("AddVariantWithBaseUnit", exception);
                return CatalogResult.Failure("CatalogPersistenceFailure");
            }
        }
    }

    public async Task<CatalogResult> SaveProductAsync(Product product, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(product);

        var variantsWithBarcodes = product.Variants
            .Where(v => !string.IsNullOrWhiteSpace(v.Barcode)
                && (_dbContext.Entry(v).State is EntityState.Detached or EntityState.Added
                    || (_dbContext.Entry(v).State == EntityState.Modified
                        && _dbContext.Entry(v).Property(x => x.Barcode).IsModified)))
            .ToList();

        var identityModified = _dbContext.Entry(product).State is EntityState.Detached or EntityState.Added
            || (_dbContext.Entry(product).State == EntityState.Modified
                && (_dbContext.Entry(product).Property(p => p.Name).IsModified
                    || _dbContext.Entry(product).Property(CatalogModelConstants.CategoryIdProperty).IsModified
                    || _dbContext.Entry(product).Property(CatalogModelConstants.BrandIdProperty).IsModified));

        if (variantsWithBarcodes.Count == 0 && !identityModified)
        {
            try
            {
                if (_dbContext.Entry(product).State == EntityState.Detached)
                {
                    _dbContext.Products.Add(product);
                }
                else
                {
                    foreach (var variant in product.Variants)
                    {
                        if (_dbContext.Entry(variant).State == EntityState.Detached)
                        {
                            _dbContext.ProductVariants.Add(variant);
                        }
                    }
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
                return CatalogResult.Success();
            }
            catch (OperationCanceledException)
            {
                _dbContext.ChangeTracker.Clear();
                return new CatalogResult(CatalogOutcome.Cancelled);
            }
            catch (DbUpdateException exception)
            {
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("SaveProduct", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("SaveProduct", exception);
                return CatalogResult.Failure("CatalogPersistenceFailure");
            }
        }

        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SaveProduct.BeginTransaction", exception);
            return CatalogResult.Failure("CatalogPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                if (identityModified)
                {
                    var nameLock = await AcquireResourceLocksAsync(
                        transaction,
                        [BuildProductIdentityLockKey(product.Name, product.CategoryId, product.BrandId)],
                        cancellationToken);
                    if (nameLock.Outcome != CatalogOutcome.Succeeded)
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return nameLock;
                    }

                    if (await ProductNameExistsAsync(product.Name, product.CategoryId, product.BrandId, product.Id, cancellationToken))
                    {
                        await RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return CatalogResult.Conflict("ProductNameConflict", "Name", "A Product with the same Name, Category, and Brand already exists.");
                    }
                }

                var barcodeValidation = await LockAndValidateVariantBarcodesAsync(transaction, variantsWithBarcodes, cancellationToken);
                if (barcodeValidation.Outcome != CatalogOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return barcodeValidation;
                }

                if (_dbContext.Entry(product).State == EntityState.Detached)
                {
                    _dbContext.Products.Add(product);
                }
                else
                {
                    foreach (var variant in product.Variants)
                    {
                        if (_dbContext.Entry(variant).State == EntityState.Detached)
                        {
                            _dbContext.ProductVariants.Add(variant);
                        }
                    }
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return CatalogResult.Success();
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return new CatalogResult(CatalogOutcome.Cancelled);
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return MapDbUpdateException("SaveProduct", exception);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogPersistenceFailure("SaveProduct", exception);
                return CatalogResult.Failure("CatalogPersistenceFailure");
            }
        }
    }

    public async Task<CatalogResult> SaveCategoryAsync(Category category, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(category);

        try
        {
            if (_dbContext.Entry(category).State == EntityState.Detached)
            {
                _dbContext.Categories.Add(category);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateException("SaveCategory", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("SaveCategory", exception);
            return CatalogResult.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<CatalogResult> SaveBrandAsync(Brand brand, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(brand);

        try
        {
            if (_dbContext.Entry(brand).State == EntityState.Detached)
            {
                _dbContext.Brands.Add(brand);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateException("SaveBrand", exception);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogPersistenceFailure("SaveBrand", exception);
            return CatalogResult.Failure("CatalogPersistenceFailure");
        }
    }

    public async Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var (query, includeInactive, hasSize, sizeFilter, hasColor, colorFilter, hasSku, skuNormalized, hasBarcode, barcodeFilter, categoryPaths) =
                await BuildSearchQueryAsync(criteria, cancellationToken);

            var results = await ProjectProductsAsync(
                query.OrderBy(product => product.Name).ThenBy(product => product.Id),
                includeInactive, hasSize, sizeFilter, hasColor, colorFilter, hasSku, skuNormalized, hasBarcode, barcodeFilter,
                cancellationToken);

            var enrichedResults = await EnrichProductsAsync(results, categoryPaths, cancellationToken);
            return CatalogResult<IReadOnlyList<CatalogProductResult>>.Success(enrichedResults);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<CatalogProductResult>>(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("Search", exception);
            return CatalogResult<IReadOnlyList<CatalogProductResult>>.Failure("CatalogSearchFailure");
        }
    }

    public async Task<CatalogResult<CatalogPagedSearchResult>> SearchPagedAsync(
        CatalogSearchCriteria criteria,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var (query, includeInactive, hasSize, sizeFilter, hasColor, colorFilter, hasSku, skuNormalized, hasBarcode, barcodeFilter, categoryPaths) =
                await BuildSearchQueryAsync(criteria, cancellationToken);

            var totalCount = await query.CountAsync(cancellationToken);
            var activeCount = await query.CountAsync(product => product.IsActive, cancellationToken);
            var inactiveCount = totalCount - activeCount;
            var totalVariantsCount = await query
                .SelectMany(product => product.Variants)
                .CountAsync(variant =>
                    (includeInactive || variant.IsActive)
                    && (!hasSize || (variant.Size != null && variant.Size.Contains(sizeFilter!)))
                    && (!hasColor || (variant.Color != null && variant.Color.Contains(colorFilter!)))
                    && (!hasSku || EF.Property<string>(variant, CatalogModelConstants.NormalizedSkuColumn) == skuNormalized)
                    && (!hasBarcode
                        || (variant.Barcode != null && variant.Barcode == barcodeFilter)
                        || _dbContext.ProductVariantUnits.Any(vu => vu.ProductVariantId == variant.Id && vu.Barcode != null && vu.Barcode == barcodeFilter)),
                    cancellationToken);

            var safePageSize = Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, 100);
            var safePageNumber = pageNumber < 1 ? 1 : pageNumber;
            var skip = (safePageNumber - 1) * safePageSize;

            var results = await ProjectProductsAsync(
                query.OrderBy(product => product.Name).ThenBy(product => product.Id).Skip(skip).Take(safePageSize),
                includeInactive, hasSize, sizeFilter, hasColor, colorFilter, hasSku, skuNormalized, hasBarcode, barcodeFilter,
                cancellationToken);

            var enrichedResults = await EnrichProductsAsync(results, categoryPaths, cancellationToken);

            return CatalogResult<CatalogPagedSearchResult>.Success(new CatalogPagedSearchResult(
                enrichedResults,
                totalCount,
                safePageNumber,
                safePageSize,
                activeCount,
                inactiveCount,
                totalVariantsCount));
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<CatalogPagedSearchResult>(CatalogOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogPersistenceFailure("SearchPaged", exception);
            return CatalogResult<CatalogPagedSearchResult>.Failure("CatalogSearchFailure");
        }
    }

    private async Task<(
        IQueryable<Product> Query,
        bool IncludeInactive,
        bool HasSize,
        string? SizeFilter,
        bool HasColor,
        string? ColorFilter,
        bool HasSku,
        string? SkuNormalized,
        bool HasBarcode,
        string? BarcodeFilter,
        IReadOnlyDictionary<Guid, string> CategoryPaths)> BuildSearchQueryAsync(
        CatalogSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        var includeInactive = criteria.IncludeInactive;
        var hasName = !string.IsNullOrWhiteSpace(criteria.Name);
        var nameFilter = criteria.Name;
        var hasDescription = !string.IsNullOrWhiteSpace(criteria.Description);
        var descriptionFilter = criteria.Description;
        var hasSize = !string.IsNullOrWhiteSpace(criteria.Size);
        var sizeFilter = criteria.Size;
        var hasColor = !string.IsNullOrWhiteSpace(criteria.Color);
        var colorFilter = criteria.Color;
        var hasSku = !string.IsNullOrWhiteSpace(criteria.Sku);
        var skuNormalized = hasSku ? criteria.Sku!.Trim().ToUpperInvariant() : null;
        var hasBarcode = !string.IsNullOrWhiteSpace(criteria.Barcode);
        var barcodeFilter = hasBarcode ? criteria.Barcode!.Trim() : null;
        var hasVariantFilter = hasSize || hasColor || hasSku || hasBarcode;

        IQueryable<Product> query = _dbContext.Products.AsNoTracking();

        if (!includeInactive)
        {
            query = query.Where(product => product.IsActive);
        }

        if (hasName)
        {
            query = query.Where(product => product.Name.Contains(nameFilter!));
        }

        if (hasDescription)
        {
            query = query.Where(product => product.Description != null && product.Description.Contains(descriptionFilter!));
        }

        var categoryNodes = await CategoryHierarchyQueries.LoadActiveNodesAsync(_dbContext, cancellationToken);
        var categoryPaths = CategoryHierarchy.BuildPathLookup(categoryNodes);

        if (criteria.CategoryId.HasValue)
        {
            var expandedCategoryIds = CategoryHierarchy.ExpandWithDescendants(categoryNodes, [criteria.CategoryId.Value]);
            query = query.Where(product => expandedCategoryIds.Contains(EF.Property<Guid>(product, CatalogModelConstants.CategoryIdProperty)));
        }

        if (criteria.BrandId.HasValue)
        {
            var brandId = criteria.BrandId.Value;
            query = query.Where(product => EF.Property<Guid?>(product, CatalogModelConstants.BrandIdProperty) == brandId);
        }

        if (hasVariantFilter)
        {
            query = query.Where(product => product.Variants.Any(variant =>
                (includeInactive || variant.IsActive)
                && (!hasSize || (variant.Size != null && variant.Size.Contains(sizeFilter!)))
                && (!hasColor || (variant.Color != null && variant.Color.Contains(colorFilter!)))
                && (!hasSku || EF.Property<string>(variant, CatalogModelConstants.NormalizedSkuColumn) == skuNormalized)
                && (!hasBarcode
                    || (variant.Barcode != null && variant.Barcode == barcodeFilter)
                    || _dbContext.ProductVariantUnits.Any(vu => vu.ProductVariantId == variant.Id && vu.Barcode != null && vu.Barcode == barcodeFilter))));
        }

        return (query, includeInactive, hasSize, sizeFilter, hasColor, colorFilter, hasSku, skuNormalized, hasBarcode, barcodeFilter, categoryPaths);
    }

    private Task<List<CatalogProductResult>> ProjectProductsAsync(
        IQueryable<Product> query,
        bool includeInactive,
        bool hasSize,
        string? sizeFilter,
        bool hasColor,
        string? colorFilter,
        bool hasSku,
        string? skuNormalized,
        bool hasBarcode,
        string? barcodeFilter,
        CancellationToken cancellationToken)
    {
        return query
            .Select(product => new CatalogProductResult(
                product.Id,
                product.Name,
                product.Description,
                EF.Property<Guid>(product, CatalogModelConstants.CategoryIdProperty),
                product.Category.Name,
                EF.Property<Guid?>(product, CatalogModelConstants.BrandIdProperty),
                product.Brand != null ? product.Brand.Name : null,
                product.IsActive,
                product.Variants
                    .Where(variant =>
                        (includeInactive || variant.IsActive)
                        && (!hasSize || (variant.Size != null && variant.Size.Contains(sizeFilter!)))
                        && (!hasColor || (variant.Color != null && variant.Color.Contains(colorFilter!)))
                        && (!hasSku || EF.Property<string>(variant, CatalogModelConstants.NormalizedSkuColumn) == skuNormalized)
                        && (!hasBarcode
                            || (variant.Barcode != null && variant.Barcode == barcodeFilter)
                            || _dbContext.ProductVariantUnits.Any(vu => vu.ProductVariantId == variant.Id && vu.Barcode != null && vu.Barcode == barcodeFilter)))
                    .OrderBy(variant => variant.Sku)
                    .Select(variant => new CatalogVariantResult(
                        variant.Id,
                        variant.Sku,
                        variant.SellingPrice,
                        variant.Barcode,
                        variant.Size,
                        variant.Color,
                        variant.IsActive,
                        variant.DefaultPurchasePrice,
                        variant.ImagePath))
                    .ToList(),
                null,
                product.ImagePath))
            .ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<CatalogProductResult>> EnrichProductsAsync(
        IReadOnlyList<CatalogProductResult> products,
        IReadOnlyDictionary<Guid, string> categoryPaths,
        CancellationToken cancellationToken)
    {
        if (products.Count == 0)
        {
            return [];
        }

        var variantIds = products.SelectMany(p => p.Variants).Select(v => v.Id).Distinct().ToList();
        var stockByVariant = await LoadStockSummaryByVariantIdsAsync(variantIds, cancellationToken);

        return products
            .Select(product =>
            {
                var enrichedVariants = product.Variants
                    .Select(v => stockByVariant.TryGetValue(v.Id, out var stock)
                        ? v with { QuantityOnHand = stock.Quantity, CurrentUnitCost = stock.CurrentUnitCost }
                        : v with { QuantityOnHand = 0m, CurrentUnitCost = null })
                    .ToList();

                return product with
                {
                    CategoryPath = categoryPaths.GetValueOrDefault(product.CategoryId, product.CategoryName),
                    Variants = enrichedVariants,
                    TotalQuantityOnHand = enrichedVariants.Sum(v => v.QuantityOnHand ?? 0m)
                };
            })
            .ToList();
    }

    private async Task<Dictionary<Guid, (decimal Quantity, decimal? CurrentUnitCost)>> LoadStockSummaryByVariantIdsAsync(
        IReadOnlyList<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        if (variantIds.Count == 0)
        {
            return [];
        }

        var rows = await _dbContext.StockBalances
            .AsNoTracking()
            .Where(b => variantIds.Contains(b.ProductVariantId))
            .GroupBy(b => b.ProductVariantId)
            .Select(g => new
            {
                VariantId = g.Key,
                TotalQty = g.Sum(x => x.QuantityOnHand),
                TotalValue = g.Sum(x => x.RemainingValue)
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            x => x.VariantId,
            x => (x.TotalQty, x.TotalQty > 0m ? (decimal?)(x.TotalValue / x.TotalQty) : null));
    }

    internal static CatalogResult MapSqlError(int errorNumber, string? message)
    {
        if (errorNumber is 2601 or 2627)
        {
            if (message is not null)
            {
                if (message.Contains(CatalogModelConstants.VariantSkuUniqueIndex, StringComparison.OrdinalIgnoreCase))
                {
                    return CatalogResult.Conflict("SkuConflict", "Sku", "The SKU is already used in the catalog.");
                }

                if (message.Contains(CatalogModelConstants.VariantBarcodeUniqueIndex, StringComparison.OrdinalIgnoreCase))
                {
                    return CatalogResult.Conflict("BarcodeConflict", "Barcode", "The Barcode is already assigned to another Variant.");
                }

                if (message.Contains(CatalogModelConstants.CategoryNameUniqueIndex, StringComparison.OrdinalIgnoreCase))
                {
                    return CatalogResult.Conflict("CategoryNameConflict", "name", "The Category Name is already used.");
                }

                if (message.Contains(CatalogModelConstants.BrandNameUniqueIndex, StringComparison.OrdinalIgnoreCase))
                {
                    return CatalogResult.Conflict("BrandNameConflict", "name", "The Brand Name is already used.");
                }

                if (message.Contains(CatalogModelConstants.UnitOfMeasureNameUniqueIndex, StringComparison.OrdinalIgnoreCase))
                {
                    return CatalogResult.Conflict("UnitNameConflict", "name", "A unit of measure with this name already exists.");
                }

                if (message.Contains(CatalogModelConstants.ProductVariantUnitUniqueIndex, StringComparison.OrdinalIgnoreCase))
                {
                    return CatalogResult.Conflict("VariantUnitConflict", "unitOfMeasureId", "This unit is already assigned to the variant.");
                }

                if (message.Contains(CatalogModelConstants.ProductVariantUnitBarcodeUniqueIndex, StringComparison.OrdinalIgnoreCase))
                {
                    return CatalogResult.Conflict("BarcodeConflict", "barcode", "The Barcode is already assigned.");
                }
            }

            return CatalogResult.Conflict("CatalogConflict", null, "A catalog uniqueness conflict occurred.");
        }

        if (errorNumber == 547 && message is not null)
        {
            if (message.Contains(CatalogModelConstants.SellingPriceNonNegativeCheckConstraint, StringComparison.OrdinalIgnoreCase))
            {
                return CatalogResult.Validation(new CatalogError(
                    "InvalidSellingPrice",
                    "SellingPrice",
                    "Selling Price cannot be negative."));
            }

            if (message.Contains(CatalogModelConstants.DefaultPurchasePriceNonNegativeCheckConstraint, StringComparison.OrdinalIgnoreCase))
            {
                return CatalogResult.Validation(new CatalogError(
                    "InvalidDefaultPurchasePrice",
                    "DefaultPurchasePrice",
                    "Default Purchase Price cannot be negative."));
            }
        }

        return CatalogResult.Failure("CatalogPersistenceFailure");
    }

    private CatalogResult MapDbUpdateException(string operation, DbUpdateException exception)
    {
        if (FindSqlException(exception) is { } sqlException)
        {
            var mapped = MapSqlError(sqlException.Number, sqlException.Message);
            if (mapped.Outcome != CatalogOutcome.Failure)
            {
                return mapped;
            }
        }

        LogPersistenceFailure(operation, exception);
        return CatalogResult.Failure("CatalogPersistenceFailure");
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

    private const int BarcodeAppLockTimeoutMs = 10_000;

    private async Task<CatalogResult> LockAndValidateVariantBarcodesAsync(
        IDbContextTransaction transaction,
        IReadOnlyList<ProductVariant> variants,
        CancellationToken cancellationToken)
    {
        var barcodesToCheck = variants
            .Where(v => !string.IsNullOrWhiteSpace(v.Barcode))
            .Select(v => (VariantId: (Guid?)v.Id, Barcode: v.Barcode!.Trim()))
            .ToList();

        if (barcodesToCheck.Count == 0)
        {
            return CatalogResult.Success();
        }

        var lockResult = await AcquireBarcodeLocksAsync(
            transaction,
            barcodesToCheck.Select(x => x.Barcode),
            cancellationToken);
        if (lockResult.Outcome != CatalogOutcome.Succeeded)
        {
            return lockResult;
        }

        foreach (var item in barcodesToCheck)
        {
            if (await VariantUnitBarcodeExistsAsync(item.Barcode, null, cancellationToken)
                || await BarcodeExistsAsync(item.Barcode, item.VariantId, cancellationToken))
            {
                return CatalogResult.Conflict("BarcodeConflict", "Barcode", "The Barcode is already assigned to another Variant or unit.");
            }
        }

        return CatalogResult.Success();
    }

    private Task<CatalogResult> AcquireBarcodeLocksAsync(
        IDbContextTransaction transaction,
        IEnumerable<string> barcodes,
        CancellationToken cancellationToken)
    {
        var resources = barcodes
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .Select(b => $"Catalog:Barcode:{b.Trim().ToUpperInvariant()}");
        return AcquireResourceLocksAsync(transaction, resources, cancellationToken);
    }

    private async Task<CatalogResult> AcquireResourceLocksAsync(
        IDbContextTransaction transaction,
        IEnumerable<string> resources,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
            || transaction.GetDbTransaction() is not SqlTransaction sqlTransaction)
        {
            return CatalogResult.Success();
        }

        var lockKeys = resources
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();

        foreach (var resource in lockKeys)
        {
            var truncatedResource = resource.Length <= 255 ? resource : resource[..255];
            await using var command = sqlConnection.CreateCommand();
            command.Transaction = sqlTransaction;
            command.CommandTimeout = 30;
            command.CommandText = """
                DECLARE @result int;
                EXEC @result = sp_getapplock
                    @Resource = @resource,
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction',
                    @LockTimeout = @lockTimeout;
                SELECT @result;
                """;
            command.Parameters.Add(new SqlParameter("@resource", truncatedResource));
            command.Parameters.Add(new SqlParameter("@lockTimeout", BarcodeAppLockTimeoutMs));

            var rawResult = await command.ExecuteScalarAsync(cancellationToken);
            var code = rawResult is int intResult ? intResult : Convert.ToInt32(rawResult);
            if (code < 0)
            {
                _logger.LogWarning("Failed to acquire application lock for resource with code {Code}.", code);
                return CatalogResult.Failure("CatalogPersistenceFailure");
            }
        }

        return CatalogResult.Success();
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
            "Catalog persistence operation {Operation} failed with {ExceptionType}.",
            operation,
            exception.GetType().FullName);
    }
}
