using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Authentication;
using System.Security.Claims;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[Authorize]
public sealed class InventoryController : Controller
{
    private const string DefaultWarehouseMissingCode = "DefaultWarehouseMissing";
    private const string StocktakeBalanceDriftedCode = "StocktakeBalanceDrifted";
    private const string InsufficientStockCode = "InsufficientStock";

    private readonly IInventoryUseCases _inventory;
    private readonly ICatalogUseCases _catalog;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public InventoryController(
        IInventoryUseCases inventory,
        ICatalogUseCases catalog,
        IStringLocalizer<SharedResource> localizer)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(localizer);
        _inventory = inventory;
        _catalog = catalog;
        _localizer = localizer;
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryBalances)]
    public async Task<IActionResult> Index(StockBalanceSearchViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var lookups = await LoadCatalogLookupsAsync(cancellationToken);
        model.Categories = lookups.Categories;
        model.Brands = lookups.Brands;
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);

        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? InventoryDefaults.DefaultPageSize : model.PageSize;

        var result = await _inventory.SearchBalancesAsync(
            new StockBalanceSearchCriteria(
                model.Name,
                model.Size,
                model.Color,
                model.Sku,
                model.Barcode,
                model.CategoryId,
                model.BrandId,
                model.StockState,
                model.IncludeInactive,
                pageNumber,
                pageSize,
                model.WarehouseId),
            cancellationToken);

        if (result.Outcome == InventoryOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else if (IsDefaultWarehouseMissing(result.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }
        else
        {
            AddInventoryErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryBalances)]
    public async Task<IActionResult> Product(Guid id, CancellationToken cancellationToken)
    {
        var result = await _inventory.GetProductStockAsync(id, cancellationToken);
        if (result.Outcome == InventoryOutcome.NotFound)
        {
            return NotFound();
        }

        if (IsDefaultWarehouseMissing(result.Errors))
        {
            return View(new ProductStockViewModel { DefaultWarehouseMissing = true });
        }

        if (result.Outcome != InventoryOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Index));
        }

        return View(new ProductStockViewModel { Product = result.Value });
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryMovements)]
    public async Task<IActionResult> Movements(StockMovementSearchViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0 ? InventoryDefaults.DefaultPageSize : model.PageSize;

        var result = await _inventory.SearchMovementsAsync(
            new StockMovementSearchCriteria(
                model.ProductId,
                model.ProductVariantId,
                model.Sku,
                model.Barcode,
                model.MovementType,
                model.Direction,
                model.SourceType,
                model.OpeningBalanceBatchId,
                model.StocktakeSessionId,
                model.FromUtc,
                model.ToUtc,
                model.PerformedByUserId,
                pageNumber,
                pageSize,
                model.WarehouseId,
                model.StockTransferId),
            cancellationToken);

        if (result.Outcome == InventoryOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else if (IsDefaultWarehouseMissing(result.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }
        else
        {
            AddInventoryErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryBalances)]
    public async Task<IActionResult> Adjust(Guid? variantId, CancellationToken cancellationToken)
    {
        var model = new ManualAdjustmentViewModel
        {
            ProductVariantId = variantId
        };

        await PopulateAdjustmentLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.InventoryBalances)]
    public async Task<IActionResult> Adjust(ManualAdjustmentViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!ModelState.IsValid)
        {
            await PopulateAdjustmentLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var userId = GetCurrentUserId();
        var isIncrease = model.Direction == StockMovementDirection.Increase;
        var result = await _inventory.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(
                model.ProductVariantId!.Value,
                model.Direction,
                model.Quantity!.Value,
                model.Reason,
                NormalizeOptional(model.Notes),
                model.ProductId,
                isIncrease ? model.TotalValue : null,
                isIncrease ? null : model.AdjustmentCategory,
                model.WarehouseId),
            userId,
            cancellationToken);

        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Inventory_AdjustmentPosted"].Value;
            return RedirectToAction(nameof(Movements), new { productVariantId = model.ProductVariantId });
        }

        if (IsDefaultWarehouseMissing(result.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }

        AddInventoryErrors(result.Errors);
        await PopulateAdjustmentLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryOpeningBalances)]
    public async Task<IActionResult> OpeningBalances(Guid? warehouseId = null, int pageNumber = 1, int pageSize = InventoryDefaults.DefaultPageSize, CancellationToken cancellationToken = default)
    {
        var model = new OpeningBalanceBatchListViewModel
        {
            WarehouseId = warehouseId,
            PageNumber = pageNumber < 1 ? 1 : pageNumber,
            PageSize = pageSize <= 0 ? InventoryDefaults.DefaultPageSize : pageSize,
            Warehouses = await LoadActiveWarehousesAsync(cancellationToken)
        };

        var result = await _inventory.ListOpeningBalanceBatchesAsync(model.PageNumber, model.PageSize, cancellationToken, warehouseId);
        if (result.Outcome == InventoryOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else if (IsDefaultWarehouseMissing(result.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }
        else
        {
            AddInventoryErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryOpeningBalances)]
    public async Task<IActionResult> CreateOpeningBalance(CancellationToken cancellationToken)
    {
        var model = new CreateOpeningBalanceViewModel();
        await PopulateActiveVariantsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.InventoryOpeningBalances)]
    public async Task<IActionResult> CreateOpeningBalance(CreateOpeningBalanceViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!ModelState.IsValid)
        {
            await PopulateActiveVariantsAsync(model, cancellationToken);
            return View(model);
        }

        var submittedLines = model.Lines
            .Where(line => line is not null && line.ProductVariantId.HasValue && line.Quantity.HasValue)
            .ToList();

        var lines = new List<OpeningBalanceLineInput>(submittedLines.Count);
        for (var idx = 0; idx < submittedLines.Count; idx++)
        {
            var line = submittedLines[idx];
            var totalValue = line.UnitCost.HasValue && line.Quantity.HasValue
                ? MoneyValidation.Round2(line.Quantity.Value * line.UnitCost.Value)
                : line.TotalValue;
            line.TotalValue = totalValue;

            var baseQuantity = line.Quantity!.Value;
            if (line.UnitOfMeasureId.HasValue)
            {
                var unitsRes = await _catalog.ListVariantUnitsAsync(line.ProductVariantId!.Value, includeInactive: false, cancellationToken);
                var matchedUnit = unitsRes.Outcome == CatalogOutcome.Succeeded
                    ? unitsRes.Value?.FirstOrDefault(u => u.UnitOfMeasureId == line.UnitOfMeasureId.Value)
                    : null;
                if (matchedUnit is null)
                {
                    ModelState.AddModelError(string.Empty, _localizer["Catalog_Error_InvalidUnit"].Value);
                    await PopulateActiveVariantsAsync(model, cancellationToken);
                    return View(model);
                }

                if (!matchedUnit.AllowFractions && line.Quantity.Value != decimal.Truncate(line.Quantity.Value))
                {
                    ModelState.AddModelError(string.Empty, _localizer["Inventory_Error_QuantityScale"].Value);
                    await PopulateActiveVariantsAsync(model, cancellationToken);
                    return View(model);
                }

                try
                {
                    baseQuantity = QuantityValidation.ComputeBaseQuantity(line.Quantity.Value, matchedUnit.ConversionFactor);
                }
                catch (ArgumentOutOfRangeException)
                {
                    ModelState.AddModelError(string.Empty, _localizer["Inventory_Error_QuantityOutOfRange"].Value);
                    await PopulateActiveVariantsAsync(model, cancellationToken);
                    return View(model);
                }
            }

            lines.Add(new OpeningBalanceLineInput(
                line.ProductVariantId!.Value,
                baseQuantity,
                line.ProductId,
                totalValue));
        }

        var result = await _inventory.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput(lines, NormalizeOptional(model.Notes), model.WarehouseId),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Inventory_OpeningBalancePosted"].Value;
            return RedirectToAction(nameof(OpeningBalanceDetails), new { id = result.Value });
        }

        if (IsDefaultWarehouseMissing(result.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }

        AddInventoryErrors(result.Errors);
        await PopulateActiveVariantsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryOpeningBalances)]
    public async Task<IActionResult> OpeningBalanceDetails(Guid id, CancellationToken cancellationToken)
    {
        var result = await _inventory.GetOpeningBalanceBatchAsync(id, cancellationToken);
        if (result.Outcome == InventoryOutcome.NotFound)
        {
            return NotFound();
        }

        if (IsDefaultWarehouseMissing(result.Errors))
        {
            return View(new OpeningBalanceDetailsViewModel { DefaultWarehouseMissing = true });
        }

        if (result.Outcome != InventoryOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(OpeningBalances));
        }

        return View(new OpeningBalanceDetailsViewModel { Batch = result.Value });
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryStocktakes)]
    public async Task<IActionResult> Stocktakes(
        StocktakeStatus? status = null,
        int pageNumber = 1,
        int pageSize = InventoryDefaults.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var model = new StocktakeListViewModel
        {
            Status = status,
            PageNumber = pageNumber < 1 ? 1 : pageNumber,
            PageSize = pageSize <= 0 ? InventoryDefaults.DefaultPageSize : pageSize
        };

        var result = await _inventory.ListStocktakeSessionsAsync(status, model.PageNumber, model.PageSize, cancellationToken);
        if (result.Outcome == InventoryOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else if (IsDefaultWarehouseMissing(result.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }
        else
        {
            AddInventoryErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryStocktakes)]
    public async Task<IActionResult> CreateStocktake(CancellationToken cancellationToken)
    {
        var model = new CreateStocktakeViewModel();
        await PopulateStocktakeLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.InventoryStocktakes)]
    public async Task<IActionResult> CreateStocktake(CreateStocktakeViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!ModelState.IsValid)
        {
            await PopulateStocktakeLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var input = new CreateStocktakeInput(
            model.ScopeType,
            model.ScopeType == StocktakeScopeType.Subset ? model.ProductIds.Where(id => id != Guid.Empty).ToList() : null,
            model.ScopeType == StocktakeScopeType.Subset ? model.CategoryIds.Where(id => id != Guid.Empty).ToList() : null,
            model.ScopeType == StocktakeScopeType.Subset ? model.BrandIds.Where(id => id != Guid.Empty).ToList() : null,
            model.ScopeType == StocktakeScopeType.Subset ? model.GetCombinedVariantIds() : null,
            NormalizeOptional(model.Notes),
            model.WarehouseId);

        var result = await _inventory.CreateStocktakeDraftAsync(input, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            return RedirectToAction(nameof(StocktakeDetails), new { id = result.Value });
        }

        if (IsDefaultWarehouseMissing(result.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }

        AddInventoryErrors(result.Errors);
        await PopulateStocktakeLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryStocktakes)]
    public async Task<IActionResult> StocktakeDetails(Guid id, CancellationToken cancellationToken)
    {
        var result = await _inventory.GetStocktakeSessionAsync(id, cancellationToken);
        if (result.Outcome == InventoryOutcome.NotFound)
        {
            return NotFound();
        }

        if (IsDefaultWarehouseMissing(result.Errors))
        {
            return View(new StocktakeDetailsViewModel { DefaultWarehouseMissing = true });
        }

        if (result.Outcome != InventoryOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Stocktakes));
        }

        return View(new StocktakeDetailsViewModel { Session = result.Value });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.InventoryStocktakes)]
    public async Task<IActionResult> SaveStocktakeCounts(SaveStocktakeCountsViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!ModelState.IsValid)
        {
            var reload = await _inventory.GetStocktakeSessionAsync(model.SessionId, cancellationToken);
            if (reload.Outcome == InventoryOutcome.Succeeded && reload.Value is not null)
            {
                return View(nameof(StocktakeDetails), new StocktakeDetailsViewModel { Session = reload.Value });
            }

            return RedirectToAction(nameof(StocktakeDetails), new { id = model.SessionId });
        }

        var lines = model.Lines
            .Where(line => line is not null && line.PhysicalQuantity.HasValue)
            .Select(line => new StocktakeCountLineInput(
                line.ProductVariantId,
                line.PhysicalQuantity!.Value,
                NormalizeOptional(line.Notes),
                line.TotalValue))
            .ToList();

        var result = await _inventory.SaveStocktakeCountsAsync(
            new SaveStocktakeCountsInput(model.SessionId, lines),
            cancellationToken);

        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Inventory_StocktakeSaved"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(StocktakeDetails), new { id = model.SessionId });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.InventoryStocktakes)]
    public async Task<IActionResult> RefreshStocktakeSnapshots(Guid sessionId, CancellationToken cancellationToken)
    {
        var result = await _inventory.RefreshStocktakeSnapshotsAsync(sessionId, cancellationToken);
        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Inventory_SnapshotsRefreshed"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(StocktakeDetails), new { id = sessionId });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.InventoryStocktakes)]
    public async Task<IActionResult> PostStocktake(Guid sessionId, CancellationToken cancellationToken)
    {
        var result = await _inventory.PostStocktakeAsync(sessionId, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Inventory_StocktakePosted"].Value;
            return RedirectToAction(nameof(StocktakeDetails), new { id = sessionId });
        }

        var driftItems = ExtractDriftItems(result.Errors);
        if (driftItems.Count > 0)
        {
            var detailResult = await _inventory.GetStocktakeSessionAsync(sessionId, cancellationToken);
            if (detailResult.Outcome == InventoryOutcome.Succeeded && detailResult.Value is not null)
            {
                AddInventoryErrors(result.Errors);
                return View(nameof(StocktakeDetails), new StocktakeDetailsViewModel
                {
                    Session = detailResult.Value,
                    DriftItems = driftItems
                });
            }
        }

        TempData["Error"] = LocalizeFirstError(result.Errors);
        return RedirectToAction(nameof(StocktakeDetails), new { id = sessionId });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.InventoryStocktakes)]
    public async Task<IActionResult> CancelStocktake(Guid sessionId, CancellationToken cancellationToken)
    {
        var result = await _inventory.CancelStocktakeAsync(sessionId, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Inventory_StocktakeCancelled"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(StocktakeDetails), new { id = sessionId });
    }

    private string GetCurrentUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    private async Task<(IReadOnlyList<CatalogCategoryResult> Categories, IReadOnlyList<CatalogBrandResult> Brands)> LoadCatalogLookupsAsync(
        CancellationToken cancellationToken)
    {
        var categoriesResult = await _catalog.ListCategoriesAsync(cancellationToken);
        var brandsResult = await _catalog.ListBrandsAsync(cancellationToken);
        return (
            categoriesResult.Outcome == CatalogOutcome.Succeeded ? categoriesResult.Value ?? [] : [],
            brandsResult.Outcome == CatalogOutcome.Succeeded ? brandsResult.Value ?? [] : []);
    }

    private async Task<IReadOnlyList<WarehouseSummaryResult>> LoadActiveWarehousesAsync(CancellationToken cancellationToken)
    {
        var result = await _inventory.ListWarehousesAsync(cancellationToken);
        return result.Outcome == InventoryOutcome.Succeeded && result.Value is not null
            ? result.Value.Where(w => w.IsActive).ToList()
            : [];
    }

    private async Task PopulateAdjustmentLookupsAsync(ManualAdjustmentViewModel model, CancellationToken cancellationToken)
    {
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        if (!model.WarehouseId.HasValue)
        {
            model.WarehouseId = model.Warehouses.FirstOrDefault(w => w.IsDefault)?.Id ?? model.Warehouses.FirstOrDefault()?.Id;
        }

        var balances = await LoadAllStockBalancesAsync(includeInactive: true, model.WarehouseId, cancellationToken);

        if (balances.Outcome == InventoryOutcome.Succeeded && balances.Value is not null)
        {
            model.AvailableVariants = balances.Value;
        }
        else if (IsDefaultWarehouseMissing(balances.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }
        else
        {
            AddInventoryErrors(balances.Errors);
        }

        if (model.ProductVariantId.HasValue && model.ProductVariantId.Value != Guid.Empty)
        {
            var variantResult = await _inventory.GetVariantStockAsync(
                model.ProductVariantId.Value,
                cancellationToken,
                model.WarehouseId);
            if (variantResult.Outcome == InventoryOutcome.Succeeded)
            {
                model.SelectedVariant = variantResult.Value;
                model.ProductId = variantResult.Value?.ProductId;
            }
            else if (IsDefaultWarehouseMissing(variantResult.Errors))
            {
                model.DefaultWarehouseMissing = true;
            }
        }
    }

    private async Task PopulateActiveVariantsAsync(CreateOpeningBalanceViewModel model, CancellationToken cancellationToken)
    {
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        if (!model.WarehouseId.HasValue)
        {
            model.WarehouseId = model.Warehouses.FirstOrDefault(w => w.IsDefault)?.Id ?? model.Warehouses.FirstOrDefault()?.Id;
        }

        var balances = await LoadAllStockBalancesAsync(includeInactive: false, model.WarehouseId, cancellationToken);

        if (balances.Outcome == InventoryOutcome.Succeeded && balances.Value is not null)
        {
            model.ActiveVariants = balances.Value;
            var unitsMap = new Dictionary<Guid, IReadOnlyList<ClothingStoreERP.Application.Catalog.ProductVariantUnitResult>>();
            foreach (var v in model.ActiveVariants)
            {
                var unitsRes = await _catalog.ListVariantUnitsAsync(v.ProductVariantId, includeInactive: false, cancellationToken);
                if (unitsRes.Outcome == CatalogOutcome.Succeeded && unitsRes.Value is { Count: > 0 })
                {
                    unitsMap[v.ProductVariantId] = unitsRes.Value;
                }
            }
            model.VariantUnitsByVariantId = unitsMap;
        }
        else if (IsDefaultWarehouseMissing(balances.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }
        else
        {
            AddInventoryErrors(balances.Errors);
        }

        if (model.Lines.Count == 0)
        {
            model.Lines.Add(new OpeningBalanceLineViewModel());
        }
    }

    private async Task PopulateStocktakeLookupsAsync(CreateStocktakeViewModel model, CancellationToken cancellationToken)
    {
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        if (!model.WarehouseId.HasValue)
        {
            model.WarehouseId = model.Warehouses.FirstOrDefault(w => w.IsDefault)?.Id ?? model.Warehouses.FirstOrDefault()?.Id;
        }

        var lookups = await LoadCatalogLookupsAsync(cancellationToken);
        model.Categories = lookups.Categories;
        model.Brands = lookups.Brands;

        var productsResult = await _catalog.SearchAsync(
            new CatalogSearchCriteria(null, null, null, null, null, null, null, null, IncludeInactive: true),
            cancellationToken);
        if (productsResult.Outcome == CatalogOutcome.Succeeded)
        {
            model.Products = productsResult.Value ?? [];
        }

        var balances = await LoadAllStockBalancesAsync(includeInactive: true, model.WarehouseId, cancellationToken);

        if (balances.Outcome == InventoryOutcome.Succeeded && balances.Value is not null)
        {
            model.Variants = balances.Value;
        }
        else if (IsDefaultWarehouseMissing(balances.Errors))
        {
            model.DefaultWarehouseMissing = true;
        }
        else
        {
            AddInventoryErrors(balances.Errors);
        }
    }

    private async Task<InventoryResult<IReadOnlyList<VariantStockResult>>> LoadAllStockBalancesAsync(
        bool includeInactive,
        Guid? warehouseId,
        CancellationToken cancellationToken)
    {
        const int maxPages = 50;
        var allItems = new List<VariantStockResult>();
        var pageNumber = 1;

        while (pageNumber <= maxPages)
        {
            var pageResult = await _inventory.SearchBalancesAsync(
                new StockBalanceSearchCriteria(
                    IncludeInactive: includeInactive,
                    PageNumber: pageNumber,
                    PageSize: InventoryDefaults.MaxPageSize,
                    WarehouseId: warehouseId),
                cancellationToken);

            if (pageResult.Outcome != InventoryOutcome.Succeeded || pageResult.Value is null)
            {
                return new InventoryResult<IReadOnlyList<VariantStockResult>>(pageResult.Outcome, null, pageResult.Errors);
            }

            allItems.AddRange(pageResult.Value.Items);
            if (pageResult.Value.Items.Count < InventoryDefaults.MaxPageSize || allItems.Count >= pageResult.Value.TotalCount)
            {
                break;
            }

            pageNumber++;
        }

        return InventoryResult<IReadOnlyList<VariantStockResult>>.Success(allItems);
    }

    private void AddInventoryErrors(IReadOnlyList<InventoryError>? errors)
    {
        if (errors is null || errors.Count == 0)
        {
            ModelState.AddModelError(string.Empty, _localizer["Inventory_Error_Persistence"].Value);
            return;
        }

        foreach (var error in errors)
        {
            ModelState.AddModelError(error.Field ?? string.Empty, LocalizeError(error));
        }
    }

    private string LocalizeFirstError(IReadOnlyList<InventoryError>? errors)
    {
        if (errors is null || errors.Count == 0)
        {
            return _localizer["Inventory_Error_Persistence"].Value;
        }

        return LocalizeError(errors[0]);
    }

    private string LocalizeError(InventoryError error)
    {
        return error.Code switch
        {
            InsufficientStockCode => string.Format(
                _localizer["Inventory_Error_InsufficientStock"].Value,
                error.Sku ?? string.Empty,
                error.RequestedQuantity ?? 0m,
                error.AvailableQuantity ?? 0m),
            StocktakeBalanceDriftedCode => string.Format(
                _localizer["Inventory_Error_StocktakeBalanceDrifted"].Value,
                error.Sku ?? string.Empty,
                error.CapturedQuantity ?? 0m,
                error.AvailableQuantity ?? 0m),
            "OpeningBalanceExists" => string.Format(
                _localizer["Inventory_Error_OpeningBalanceExists"].Value,
                error.Sku ?? string.Empty),
            "CutoverDateNotConfigured" => _localizer["Inventory_Error_CutoverDateNotConfigured"].Value,
            "OpeningBalanceOwnedByAccounting" => _localizer["Inventory_Error_OpeningBalanceOwnedByAccounting"].Value,
            "OpeningBalanceNotAllowedAfterCutover" => _localizer["Inventory_Error_OpeningBalanceNotAllowedAfterCutover"].Value,
            "QuantityPositive" or "QuantityMustBePositive" => _localizer["Inventory_Error_QuantityPositive"].Value,
            "QuantityScale" or "InvalidQuantityScale" => _localizer["Inventory_Error_QuantityScale"].Value,
            "PhysicalQuantityNonNegative" or "QuantityNonNegative" => _localizer["Inventory_Error_PhysicalQuantityNonNegative"].Value,
            "PhysicalQuantityRequiredForPost" or "UncountedLines" => _localizer["Inventory_Error_PhysicalQuantityRequiredForPost"].Value,
            "ReasonRequired" => _localizer["Inventory_Error_ReasonRequired"].Value,
            "VariantNotFound" => _localizer["Inventory_Error_VariantNotFound"].Value,
            "ProductNotFound" => _localizer["Inventory_Error_ProductNotFound"].Value,
            "ProductVariantMismatch" => _localizer["Inventory_Error_ProductVariantMismatch"].Value,
            "DuplicateVariantLine" or "DuplicateVariant" => _localizer["Inventory_Error_DuplicateVariantLine"].Value,
            "AtLeastOneLine" or "EmptyBatch" => _localizer["Inventory_Error_AtLeastOneLine"].Value,
            "InactiveSkuNotAllowedForOpeningBalance" or "InactiveSku" => _localizer["Inventory_Error_InactiveSkuNotAllowedForOpeningBalance"].Value,
            "StocktakeNotDraft" or "SessionNotDraft" => _localizer["Inventory_Error_StocktakeNotDraft"].Value,
            "MovementImmutable" => _localizer["Inventory_Error_MovementImmutable"].Value,
            "LockFailed" or "LockTimeout" => _localizer["Inventory_Error_LockFailed"].Value,
            "ConcurrencyConflict" => _localizer["Inventory_Error_ConcurrencyConflict"].Value,
            DefaultWarehouseMissingCode => _localizer["Inventory_Error_DefaultWarehouseMissing"].Value,
            "SubsetSelectionRequired" => _localizer["Inventory_Error_SubsetSelectionRequired"].Value,
            "NoMatchingSkus" => _localizer["Inventory_Error_NoMatchingSkus"].Value,
            "SessionNotFound" or "StocktakeNotFound" => _localizer["Inventory_Error_SessionNotFound"].Value,
            "BatchNotFound" or "OpeningBalanceBatchNotFound" => _localizer["Inventory_Error_BatchNotFound"].Value,
            "CostBasisRequired" => !string.IsNullOrWhiteSpace(error.Sku)
                ? string.Format(_localizer["Inventory_Error_CostBasisRequiredForSku"].Value, error.Sku)
                : _localizer["Inventory_Error_CostBasisRequired"].Value,
            "InvalidTotalValue" => _localizer["Inventory_Error_InvalidTotalValue"].Value,
            "TotalValueMustBePositive" => !string.IsNullOrWhiteSpace(error.Sku)
                ? string.Format(_localizer["Inventory_Error_TotalValueMustBePositiveForSku"].Value, error.Sku)
                : _localizer["Inventory_Error_TotalValueMustBePositive"].Value,
            "InvalidAdjustmentCategory" => _localizer["Inventory_Error_InvalidAdjustmentCategory"].Value,
            "InvalidInventoryCostState" => _localizer["Inventory_Error_InvalidInventoryCostState"].Value,
            "InventoryValueWouldBecomeNegative" => _localizer["Inventory_Error_InventoryValueWouldBecomeNegative"].Value,
            "OriginalCostUnavailable" => _localizer["Inventory_Error_OriginalCostUnavailable"].Value,
            "WarehouseNotFound" => _localizer["Inventory_Error_WarehouseNotFound"].Value,
            "WarehouseCodeRequired" => _localizer["Inventory_Error_WarehouseCodeRequired"].Value,
            "WarehouseCodeTooLong" => _localizer["Inventory_Error_WarehouseCodeTooLong"].Value,
            "WarehouseNameRequired" => _localizer["Inventory_Error_WarehouseNameRequired"].Value,
            "WarehouseNameTooLong" => _localizer["Inventory_Error_WarehouseNameTooLong"].Value,
            "WarehouseCodeExists" => _localizer["Inventory_Error_WarehouseCodeExists"].Value,
            "ResponsibleUserNotFound" => _localizer["Inventory_Error_ResponsibleUserNotFound"].Value,
            "ResponsibleUserIdTooLong" => _localizer["Inventory_Error_ResponsibleUserIdTooLong"].Value,
            "CannotDeactivateDefaultWarehouse" => _localizer["Inventory_Error_CannotDeactivateDefaultWarehouse"].Value,
            "CannotSetInactiveWarehouseAsDefault" => _localizer["Inventory_Error_CannotSetInactiveWarehouseAsDefault"].Value,
            "WarehouseInactive" => _localizer["Inventory_Error_WarehouseInactive"].Value,
            "WarehouseRequired" => _localizer["Inventory_Error_WarehouseRequired"].Value,
            "SameSourceAndDestinationWarehouse" => _localizer["Inventory_Error_SameSourceAndDestinationWarehouse"].Value,
            "StockTransferNotFound" => _localizer["Inventory_Error_StockTransferNotFound"].Value,
            "StockTransferNotDraft" => _localizer["Inventory_Error_StockTransferNotDraft"].Value,
            "InvalidTransferStatus" => _localizer["Inventory_Error_InvalidTransferStatus"].Value,
            "Cancelled" => _localizer["Inventory_Error_Cancelled"].Value,
            _ => !string.IsNullOrWhiteSpace(error.Message)
                ? error.Message
                : _localizer["Inventory_Error_Persistence"].Value
        };
    }

    private static bool IsDefaultWarehouseMissing(IReadOnlyList<InventoryError>? errors)
    {
        return errors is not null && errors.Any(error => string.Equals(error.Code, DefaultWarehouseMissingCode, StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<StocktakeDriftItem> ExtractDriftItems(IReadOnlyList<InventoryError>? errors)
    {
        if (errors is null || errors.Count == 0)
        {
            return [];
        }

        return errors
            .Where(error => string.Equals(error.Code, StocktakeBalanceDriftedCode, StringComparison.OrdinalIgnoreCase))
            .Select(error => new StocktakeDriftItem(
                Guid.Empty,
                error.Sku ?? string.Empty,
                error.CapturedQuantity ?? 0m,
                error.AvailableQuantity ?? 0m))
            .ToList();
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryWarehouses)]
    public async Task<IActionResult> Warehouses(CancellationToken cancellationToken)
    {
        var model = new WarehouseListViewModel();
        await PopulateWarehouseListModelAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryWarehouses)]
    public async Task<IActionResult> CreateWarehouse(CancellationToken cancellationToken)
    {
        var model = new CreateWarehouseViewModel();
        await PopulateCreateWarehouseOptionsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.InventoryWarehouses)]
    public async Task<IActionResult> CreateWarehouse(CreateWarehouseViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!ModelState.IsValid)
        {
            await PopulateCreateWarehouseOptionsAsync(model, cancellationToken);
            return View(model);
        }

        var result = await _inventory.CreateWarehouseAsync(
            new CreateWarehouseInput(
                model.Code,
                model.Name,
                NormalizeOptional(model.ResponsibleUserId)),
            cancellationToken);

        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Inventory_WarehouseCreated"].Value;
            return RedirectToAction(nameof(Warehouses));
        }

        AddInventoryErrors(result.Errors);
        await PopulateCreateWarehouseOptionsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryWarehouses)]
    public async Task<IActionResult> EditWarehouse(Guid id, CancellationToken cancellationToken)
    {
        var result = await _inventory.GetWarehouseAsync(id, cancellationToken);
        if (result.Outcome == InventoryOutcome.NotFound)
        {
            return NotFound();
        }

        if (result.Outcome != InventoryOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Warehouses));
        }

        var warehouse = result.Value;
        var usersResult = await _inventory.ListWarehouseResponsibleUserOptionsAsync(warehouse.ResponsibleUserId, cancellationToken);

        var model = new EditWarehouseViewModel
        {
            Id = warehouse.Id,
            Code = warehouse.Code,
            Name = warehouse.Name,
            ResponsibleUserId = warehouse.ResponsibleUserId,
            IsDefault = warehouse.IsDefault,
            IsActive = warehouse.IsActive,
            UserOptions = usersResult.Outcome == InventoryOutcome.Succeeded && usersResult.Value is not null
                ? usersResult.Value
                : []
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.InventoryWarehouses)]
    public async Task<IActionResult> EditWarehouse(EditWarehouseViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!ModelState.IsValid)
        {
            await PopulateEditWarehouseMetadataAsync(model, cancellationToken);
            return View(model);
        }

        var result = await _inventory.UpdateWarehouseAsync(
            new UpdateWarehouseInput(
                model.Id,
                model.Code,
                model.Name,
                NormalizeOptional(model.ResponsibleUserId)),
            cancellationToken);

        if (result.Outcome == InventoryOutcome.NotFound)
        {
            return NotFound();
        }

        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Inventory_WarehouseUpdated"].Value;
            return RedirectToAction(nameof(Warehouses));
        }

        AddInventoryErrors(result.Errors);
        await PopulateEditWarehouseMetadataAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.InventoryWarehouses)]
    public async Task<IActionResult> ToggleWarehouseStatus(Guid id, bool activate, CancellationToken cancellationToken)
    {
        var result = await _inventory.SetWarehouseActiveAsync(id, activate, cancellationToken);
        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = activate
                ? _localizer["Inventory_WarehouseActivated"].Value
                : _localizer["Inventory_WarehouseDeactivated"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Warehouses));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.InventoryWarehouses)]
    public async Task<IActionResult> SetDefaultWarehouse(Guid id, CancellationToken cancellationToken)
    {
        var result = await _inventory.SetDefaultWarehouseAsync(id, cancellationToken);
        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Inventory_WarehouseSetDefaultSuccess"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Warehouses));
    }

    private async Task PopulateWarehouseListModelAsync(WarehouseListViewModel model, CancellationToken cancellationToken)
    {
        var warehousesResult = await _inventory.ListWarehousesAsync(cancellationToken);
        if (warehousesResult.Outcome == InventoryOutcome.Succeeded && warehousesResult.Value is not null)
        {
            model.Warehouses = warehousesResult.Value;
        }
        else
        {
            AddInventoryErrors(warehousesResult.Errors);
        }
    }

    private async Task PopulateCreateWarehouseOptionsAsync(CreateWarehouseViewModel model, CancellationToken cancellationToken)
    {
        var usersResult = await _inventory.ListWarehouseResponsibleUserOptionsAsync(null, cancellationToken);
        model.UserOptions = usersResult.Outcome == InventoryOutcome.Succeeded && usersResult.Value is not null
            ? usersResult.Value
            : [];
    }

    private async Task PopulateEditWarehouseMetadataAsync(EditWarehouseViewModel model, CancellationToken cancellationToken)
    {
        var existingResult = await _inventory.GetWarehouseAsync(model.Id, cancellationToken);
        string? includeUserId = model.ResponsibleUserId;
        if (existingResult.Outcome == InventoryOutcome.Succeeded && existingResult.Value is not null)
        {
            model.IsDefault = existingResult.Value.IsDefault;
            model.IsActive = existingResult.Value.IsActive;
            includeUserId = existingResult.Value.ResponsibleUserId;
        }

        var usersResult = await _inventory.ListWarehouseResponsibleUserOptionsAsync(includeUserId, cancellationToken);
        model.UserOptions = usersResult.Outcome == InventoryOutcome.Succeeded && usersResult.Value is not null
            ? usersResult.Value
            : [];
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryTransfers)]
    public async Task<IActionResult> Transfers(
        StockTransferStatus? status = null,
        Guid? warehouseId = null,
        int pageNumber = 1,
        int pageSize = InventoryDefaults.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var model = new StockTransferListViewModel
        {
            Status = status,
            WarehouseId = warehouseId,
            PageNumber = pageNumber < 1 ? 1 : pageNumber,
            PageSize = pageSize <= 0 ? InventoryDefaults.DefaultPageSize : pageSize,
            Warehouses = await LoadActiveWarehousesAsync(cancellationToken)
        };

        var result = await _inventory.ListStockTransfersAsync(status, warehouseId, model.PageNumber, model.PageSize, cancellationToken);
        if (result.Outcome == InventoryOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddInventoryErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryTransfers)]
    public async Task<IActionResult> CreateTransfer(CancellationToken cancellationToken)
    {
        var model = new CreateStockTransferViewModel();
        await PopulateTransferLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.InventoryTransfers)]
    public async Task<IActionResult> CreateTransfer(CreateStockTransferViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!ModelState.IsValid)
        {
            await PopulateTransferLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var lines = model.Lines
            .Where(l => l is not null && l.ProductVariantId.HasValue && l.Quantity.HasValue)
            .Select(l => new StockTransferLineInput(
                l.ProductVariantId!.Value,
                l.Quantity!.Value,
                NormalizeOptional(l.Notes)))
            .ToList();

        var input = new CreateStockTransferInput(
            model.FromWarehouseId!.Value,
            model.ToWarehouseId!.Value,
            model.TransferDate,
            lines,
            NormalizeOptional(model.Notes),
            model.PostImmediately);

        var result = await _inventory.CreateStockTransferAsync(input, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = model.PostImmediately
                ? _localizer["Inventory_TransferPosted"].Value
                : _localizer["Inventory_TransferDraftCreated"].Value;
            return RedirectToAction(nameof(TransferDetails), new { id = result.Value });
        }

        if (result.Value != Guid.Empty)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(TransferDetails), new { id = result.Value });
        }

        AddInventoryErrors(result.Errors);
        await PopulateTransferLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.InventoryTransfers)]
    public async Task<IActionResult> TransferDetails(Guid id, CancellationToken cancellationToken)
    {
        var result = await _inventory.GetStockTransferAsync(id, cancellationToken);
        if (result.Outcome == InventoryOutcome.NotFound)
        {
            return NotFound();
        }

        if (result.Outcome != InventoryOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Transfers));
        }

        return View(new StockTransferDetailsViewModel { Transfer = result.Value });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.InventoryTransfers)]
    public async Task<IActionResult> PostTransfer(Guid id, CancellationToken cancellationToken)
    {
        var result = await _inventory.PostStockTransferAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Inventory_TransferPosted"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(TransferDetails), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.InventoryTransfers)]
    public async Task<IActionResult> CancelTransfer(Guid id, CancellationToken cancellationToken)
    {
        var result = await _inventory.CancelStockTransferAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Outcome == InventoryOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Inventory_TransferCancelled"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(TransferDetails), new { id });
    }

    private async Task PopulateTransferLookupsAsync(CreateStockTransferViewModel model, CancellationToken cancellationToken)
    {
        model.Warehouses = await LoadActiveWarehousesAsync(cancellationToken);
        if (!model.FromWarehouseId.HasValue)
        {
            model.FromWarehouseId = model.Warehouses.FirstOrDefault(w => w.IsDefault)?.Id ?? model.Warehouses.FirstOrDefault()?.Id;
        }

        if (!model.ToWarehouseId.HasValue)
        {
            model.ToWarehouseId = model.Warehouses.FirstOrDefault(w => w.Id != model.FromWarehouseId)?.Id;
        }

        var balances = await LoadAllStockBalancesAsync(includeInactive: false, model.FromWarehouseId, cancellationToken);
        model.ActiveVariants = balances.Outcome == InventoryOutcome.Succeeded && balances.Value is not null
            ? balances.Value
            : [];

        if (model.Lines.Count == 0)
        {
            model.Lines.Add(new StockTransferLineViewModel());
        }
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
