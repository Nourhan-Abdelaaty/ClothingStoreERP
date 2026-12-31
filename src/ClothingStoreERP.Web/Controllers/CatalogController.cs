using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Authentication;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using ClothingStoreERP.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[Authorize]
public sealed class CatalogController : Controller
{
    private static readonly IReadOnlyDictionary<string, string> ProductFieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Name"] = nameof(CreateProductViewModel.Name),
        ["CategoryId"] = nameof(CreateProductViewModel.CategoryId),
        ["BrandId"] = nameof(CreateProductViewModel.BrandId),
        ["InitialVariants"] = nameof(CreateProductViewModel.InitialSku)
    };

    private static readonly IReadOnlyDictionary<string, string> InitialVariantFieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Sku"] = nameof(CreateProductViewModel.InitialSku),
        ["Barcode"] = nameof(CreateProductViewModel.InitialBarcode),
        ["SellingPrice"] = nameof(CreateProductViewModel.InitialSellingPrice),
        ["DefaultPurchasePrice"] = nameof(CreateProductViewModel.InitialDefaultPurchasePrice),
        ["BaseUnitId"] = nameof(CreateProductViewModel.InitialBaseUnitId)
    };

    private static readonly IReadOnlyDictionary<string, string> VariantFieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Sku"] = nameof(EditVariantViewModel.Sku),
        ["Barcode"] = nameof(EditVariantViewModel.Barcode),
        ["SellingPrice"] = nameof(EditVariantViewModel.SellingPrice),
        ["DefaultPurchasePrice"] = nameof(EditVariantViewModel.DefaultPurchasePrice),
        ["BaseUnitId"] = nameof(AddVariantViewModel.BaseUnitId)
    };

    private static readonly IReadOnlyDictionary<string, string> CategoryFieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Name"] = nameof(CategoryListViewModel.NewCategoryName),
        ["name"] = nameof(CategoryListViewModel.NewCategoryName),
        ["ParentCategoryId"] = nameof(CategoryListViewModel.NewParentCategoryId),
        ["parentCategoryId"] = nameof(CategoryListViewModel.NewParentCategoryId)
    };

    private static readonly IReadOnlyDictionary<string, string> EditCategoryFieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Name"] = nameof(EditCategoryViewModel.Name),
        ["name"] = nameof(EditCategoryViewModel.Name)
    };

    private static readonly IReadOnlyDictionary<string, string> BrandFieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Name"] = nameof(BrandListViewModel.NewBrandName),
        ["name"] = nameof(BrandListViewModel.NewBrandName)
    };

    private static readonly IReadOnlyDictionary<string, string> EditBrandFieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Name"] = nameof(EditBrandViewModel.Name),
        ["name"] = nameof(EditBrandViewModel.Name)
    };

    private static readonly IReadOnlyDictionary<string, string> UnitFieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Name"] = nameof(UnitOfMeasureListViewModel.NewName),
        ["name"] = nameof(UnitOfMeasureListViewModel.NewName),
        ["Symbol"] = nameof(UnitOfMeasureListViewModel.NewSymbol),
        ["symbol"] = nameof(UnitOfMeasureListViewModel.NewSymbol)
    };

    private static readonly IReadOnlyDictionary<string, string> EditUnitFieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Name"] = nameof(EditUnitOfMeasureViewModel.Name),
        ["name"] = nameof(EditUnitOfMeasureViewModel.Name),
        ["Symbol"] = nameof(EditUnitOfMeasureViewModel.Symbol),
        ["symbol"] = nameof(EditUnitOfMeasureViewModel.Symbol)
    };

    private static readonly IReadOnlyDictionary<string, string> EmptyFieldMap = new Dictionary<string, string>();

    private readonly ICatalogUseCases _catalog;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly IProductImageStorage _imageStorage;
    private readonly IProductExcelService _excelService;
    private readonly IProductImportUseCase _productImport;

    public CatalogController(
        ICatalogUseCases catalog,
        IStringLocalizer<SharedResource> localizer,
        IProductImageStorage imageStorage,
        IProductExcelService excelService,
        IProductImportUseCase productImport)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(imageStorage);
        ArgumentNullException.ThrowIfNull(excelService);
        ArgumentNullException.ThrowIfNull(productImport);
        _catalog = catalog;
        _localizer = localizer;
        _imageStorage = imageStorage;
        _excelService = excelService;
        _productImport = productImport;
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> Index(CatalogSearchViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.PageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        model.PageSize = model.PageSize <= 0 ? CatalogSearchViewModel.DefaultPageSize : Math.Clamp(model.PageSize, 1, 100);

        var lookups = await LoadLookupsAsync(cancellationToken);
        model.Categories = lookups.Categories;
        model.Brands = lookups.Brands;

        var result = await _catalog.SearchPagedAsync(
            new CatalogSearchCriteria(
                model.Name,
                model.Description,
                model.Size,
                model.Color,
                model.Sku,
                model.Barcode,
                model.CategoryId,
                model.BrandId,
                model.IncludeInactive),
            model.PageNumber,
            model.PageSize,
            cancellationToken);

        if (result.Outcome == CatalogOutcome.Succeeded && result.Value is not null)
        {
            model.Results = result.Value.Items;
            model.TotalCount = result.Value.TotalCount;
            model.PageNumber = result.Value.PageNumber;
            model.PageSize = result.Value.PageSize;
            model.ActiveProductsCount = result.Value.ActiveProductsCount;
            model.InactiveProductsCount = result.Value.InactiveProductsCount;
            model.TotalVariantsCount = result.Value.TotalVariantsCount;
        }
        else
        {
            AddMappedErrors(result.Errors, string.Empty, EmptyFieldMap);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var result = await _catalog.GetProductAsync(id, cancellationToken);
        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        if (result.Outcome != CatalogOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Index));
        }

        return View(result.Value);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> CreateProduct(CancellationToken cancellationToken)
    {
        var model = new CreateProductViewModel();
        await PopulateProductLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> CreateProduct(CreateProductViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            await PopulateProductLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var uploadedImages = new List<string>();
        string? productImagePath = null;
        if (model.ImageFile is not null && model.ImageFile.Length > 0)
        {
            var saveResult = await _imageStorage.SaveAsync(model.ImageFile, cancellationToken);
            if (!saveResult.Succeeded)
            {
                ModelState.AddModelError(nameof(model.ImageFile), _localizer[saveResult.ErrorKey ?? "Catalog_Image_Invalid"].Value);
                await PopulateProductLookupsAsync(model, cancellationToken);
                return View(model);
            }

            productImagePath = saveResult.ImagePath;
            if (productImagePath is not null)
            {
                uploadedImages.Add(productImagePath);
            }
        }

        string? initialVariantImagePath = null;
        if (model.InitialImageFile is not null && model.InitialImageFile.Length > 0)
        {
            var saveResult = await _imageStorage.SaveAsync(model.InitialImageFile, cancellationToken);
            if (!saveResult.Succeeded)
            {
                CleanupUploadedImages(uploadedImages);
                ModelState.AddModelError(nameof(model.InitialImageFile), _localizer[saveResult.ErrorKey ?? "Catalog_Image_Invalid"].Value);
                await PopulateProductLookupsAsync(model, cancellationToken);
                return View(model);
            }

            initialVariantImagePath = saveResult.ImagePath;
            if (initialVariantImagePath is not null)
            {
                uploadedImages.Add(initialVariantImagePath);
            }
        }

        var initialVariants = new List<CreateVariantInput>
        {
            new(
                null,
                model.InitialSellingPrice!.Value,
                NormalizeOptional(model.InitialBarcode),
                NormalizeOptional(model.InitialSize),
                NormalizeOptional(model.InitialColor),
                model.InitialBaseUnitId,
                model.InitialDefaultPurchasePrice,
                initialVariantImagePath)
        };

        if (model.AdditionalVariants is { Count: > 0 })
        {
            for (var i = 0; i < model.AdditionalVariants.Count; i++)
            {
                var extra = model.AdditionalVariants[i];
                if (extra is null)
                {
                    continue;
                }

                string? extraImagePath = null;
                if (extra.ImageFile is not null && extra.ImageFile.Length > 0)
                {
                    var saveResult = await _imageStorage.SaveAsync(extra.ImageFile, cancellationToken);
                    if (!saveResult.Succeeded)
                    {
                        CleanupUploadedImages(uploadedImages);
                        ModelState.AddModelError($"AdditionalVariants[{i}].ImageFile", _localizer[saveResult.ErrorKey ?? "Catalog_Image_Invalid"].Value);
                        await PopulateProductLookupsAsync(model, cancellationToken);
                        return View(model);
                    }

                    extraImagePath = saveResult.ImagePath;
                    if (extraImagePath is not null)
                    {
                        uploadedImages.Add(extraImagePath);
                    }
                }

                initialVariants.Add(new CreateVariantInput(
                    null,
                    extra.SellingPrice!.Value,
                    NormalizeOptional(extra.Barcode),
                    NormalizeOptional(extra.Size),
                    NormalizeOptional(extra.Color),
                    extra.BaseUnitId,
                    extra.DefaultPurchasePrice,
                    extraImagePath));
            }
        }

        var result = await _catalog.CreateProductAsync(new CreateProductInput(
            model.Name,
            model.CategoryId!.Value,
            NormalizeOptional(model.Description),
            model.BrandId,
            initialVariants,
            productImagePath), cancellationToken);

        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Catalog_ProductCreated"].Value;
            return RedirectToAction(nameof(Details), new { id = result.Value });
        }

        CleanupUploadedImages(uploadedImages);
        await PopulateProductLookupsAsync(model, cancellationToken);
        AddMappedErrors(result.Errors, string.Empty, ProductFieldMap, InitialVariantFieldMap);
        return View(model);
    }

    private void CleanupUploadedImages(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            _imageStorage.DeleteIfExists(path);
        }
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> EditProduct(Guid id, CancellationToken cancellationToken)
    {
        var result = await _catalog.GetProductAsync(id, cancellationToken);
        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        if (result.Outcome != CatalogOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Index));
        }

        var model = new EditProductViewModel
        {
            ProductId = result.Value.Id,
            Name = result.Value.Name,
            Description = result.Value.Description,
            CategoryId = result.Value.CategoryId,
            BrandId = result.Value.BrandId,
            IsActive = result.Value.IsActive,
            CurrentImagePath = result.Value.ImagePath
        };
        await PopulateProductLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> EditProduct(EditProductViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var existingProduct = await _catalog.GetProductAsync(model.ProductId, cancellationToken);
        if (existingProduct.Outcome == CatalogOutcome.NotFound || existingProduct.Value is null)
        {
            return NotFound();
        }

        model.CurrentImagePath = existingProduct.Value.ImagePath;
        model.IsActive = existingProduct.Value.IsActive;

        if (!ModelState.IsValid)
        {
            await PopulateProductLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var updateImage = false;
        string? newImagePath = null;
        string? oldImageToDelete = null;

        if (model.ImageFile is not null && model.ImageFile.Length > 0)
        {
            var saveResult = await _imageStorage.SaveAsync(model.ImageFile, cancellationToken);
            if (!saveResult.Succeeded)
            {
                ModelState.AddModelError(nameof(model.ImageFile), _localizer[saveResult.ErrorKey ?? "Catalog_Image_Invalid"].Value);
                await PopulateProductLookupsAsync(model, cancellationToken);
                return View(model);
            }

            updateImage = true;
            newImagePath = saveResult.ImagePath;
            oldImageToDelete = existingProduct.Value.ImagePath;
        }
        else if (model.RemoveImage && !string.IsNullOrWhiteSpace(existingProduct.Value.ImagePath))
        {
            updateImage = true;
            newImagePath = null;
            oldImageToDelete = existingProduct.Value.ImagePath;
        }

        var result = await _catalog.UpdateProductAsync(new UpdateProductInput(
            model.ProductId,
            model.Name,
            model.CategoryId!.Value,
            NormalizeOptional(model.Description),
            model.BrandId,
            updateImage,
            newImagePath), cancellationToken);

        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            if (oldImageToDelete is not null)
            {
                _imageStorage.DeleteIfExists(oldImageToDelete);
            }

            TempData["Success"] = _localizer["Catalog_ProductUpdated"].Value;
            return RedirectToAction(nameof(Details), new { id = model.ProductId });
        }

        if (newImagePath is not null)
        {
            _imageStorage.DeleteIfExists(newImagePath);
        }

        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        await PopulateProductLookupsAsync(model, cancellationToken);
        AddMappedErrors(result.Errors, string.Empty, ProductFieldMap);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> ActivateProduct(Guid id, CancellationToken cancellationToken)
    {
        var result = await _catalog.ActivateProductAsync(id, cancellationToken);
        return RedirectAfterProductStatusChange(id, result, "Catalog_ProductActivated");
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> DeactivateProduct(Guid id, CancellationToken cancellationToken)
    {
        var result = await _catalog.DeactivateProductAsync(id, cancellationToken);
        return RedirectAfterProductStatusChange(id, result, "Catalog_ProductDeactivated");
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> AddVariant(Guid productId, CancellationToken cancellationToken)
    {
        var product = await _catalog.GetProductAsync(productId, cancellationToken);
        if (product.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        if (product.Outcome != CatalogOutcome.Succeeded || product.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(product.Errors);
            return RedirectToAction(nameof(Index));
        }

        var unitsResult = await _catalog.ListUnitsOfMeasureAsync(includeInactive: false, cancellationToken);
        return View(new AddVariantViewModel
        {
            ProductId = product.Value.Id,
            ProductName = product.Value.Name,
            ProductImagePath = product.Value.ImagePath,
            Units = unitsResult.Outcome == CatalogOutcome.Succeeded ? (unitsResult.Value ?? []) : []
        });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> AddVariant(AddVariantViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            await ReloadAddVariantContextAsync(model, cancellationToken);
            return View(model);
        }

        string? uploadedImagePath = null;
        if (model.ImageFile is not null && model.ImageFile.Length > 0)
        {
            var saveResult = await _imageStorage.SaveAsync(model.ImageFile, cancellationToken);
            if (!saveResult.Succeeded)
            {
                ModelState.AddModelError(nameof(model.ImageFile), _localizer[saveResult.ErrorKey ?? "Catalog_Image_Invalid"].Value);
                await ReloadAddVariantContextAsync(model, cancellationToken);
                return View(model);
            }

            uploadedImagePath = saveResult.ImagePath;
        }

        // SKU is strictly system-generated across all screens.
        var result = await _catalog.AddVariantAsync(
            model.ProductId,
            new CreateVariantInput(
                null,
                model.SellingPrice!.Value,
                NormalizeOptional(model.Barcode),
                NormalizeOptional(model.Size),
                NormalizeOptional(model.Color),
                model.BaseUnitId,
                model.DefaultPurchasePrice,
                uploadedImagePath),
            cancellationToken);

        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Catalog_VariantAdded"].Value;
            return RedirectToAction(nameof(Details), new { id = model.ProductId });
        }

        if (uploadedImagePath is not null)
        {
            _imageStorage.DeleteIfExists(uploadedImagePath);
        }

        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        await ReloadAddVariantContextAsync(model, cancellationToken);
        AddMappedErrors(result.Errors, string.Empty, VariantFieldMap);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> EditVariant(Guid productId, Guid variantId, CancellationToken cancellationToken)
    {
        var result = await _catalog.GetVariantAsync(productId, variantId, cancellationToken);
        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        if (result.Outcome != CatalogOutcome.Succeeded || result.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Details), new { id = productId });
        }

        var variant = result.Value;
        return View(new EditVariantViewModel
        {
            ProductId = variant.ProductId,
            VariantId = variant.Id,
            ProductName = variant.ProductName,
            Sku = variant.Sku,
            SellingPrice = variant.SellingPrice,
            DefaultPurchasePrice = variant.DefaultPurchasePrice,
            Barcode = variant.Barcode,
            Size = variant.Size,
            Color = variant.Color,
            CurrentImagePath = variant.ImagePath,
            ProductImagePath = variant.ProductImagePath,
            IsActive = variant.IsActive
        });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> EditVariant(EditVariantViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        var existingVariant = await _catalog.GetVariantAsync(model.ProductId, model.VariantId, cancellationToken);
        if (existingVariant.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        if (existingVariant.Outcome != CatalogOutcome.Succeeded || existingVariant.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(existingVariant.Errors);
            return RedirectToAction(nameof(Details), new { id = model.ProductId });
        }

        model.Sku = existingVariant.Value.Sku;
        model.CurrentImagePath = existingVariant.Value.ImagePath;
        model.ProductImagePath = existingVariant.Value.ProductImagePath;
        model.IsActive = existingVariant.Value.IsActive;

        if (!ModelState.IsValid)
        {
            await ReloadVariantContextAsync(model, cancellationToken);
            return View(model);
        }

        var updateImage = false;
        string? newImagePath = null;
        string? oldImageToDelete = null;

        if (model.ImageFile is not null && model.ImageFile.Length > 0)
        {
            var saveResult = await _imageStorage.SaveAsync(model.ImageFile, cancellationToken);
            if (!saveResult.Succeeded)
            {
                ModelState.AddModelError(nameof(model.ImageFile), _localizer[saveResult.ErrorKey ?? "Catalog_Image_Invalid"].Value);
                await ReloadVariantContextAsync(model, cancellationToken);
                return View(model);
            }

            updateImage = true;
            newImagePath = saveResult.ImagePath;
            oldImageToDelete = existingVariant.Value.ImagePath;
        }
        else if (model.RemoveImage && !string.IsNullOrWhiteSpace(existingVariant.Value.ImagePath))
        {
            updateImage = true;
            newImagePath = null;
            oldImageToDelete = existingVariant.Value.ImagePath;
        }

        var result = await _catalog.UpdateVariantAsync(new UpdateVariantInput(
            model.ProductId,
            model.VariantId,
            existingVariant.Value.Sku,
            model.SellingPrice!.Value,
            NormalizeOptional(model.Barcode),
            NormalizeOptional(model.Size),
            NormalizeOptional(model.Color),
            UpdateDefaultPurchasePrice: true,
            DefaultPurchasePrice: model.DefaultPurchasePrice,
            UpdateImage: updateImage,
            ImagePath: newImagePath), cancellationToken);

        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            if (oldImageToDelete is not null)
            {
                _imageStorage.DeleteIfExists(oldImageToDelete);
            }

            TempData["Success"] = _localizer["Catalog_VariantUpdated"].Value;
            return RedirectToAction(nameof(Details), new { id = model.ProductId });
        }

        if (newImagePath is not null)
        {
            _imageStorage.DeleteIfExists(newImagePath);
        }

        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        await ReloadVariantContextAsync(model, cancellationToken);
        AddMappedErrors(result.Errors, string.Empty, VariantFieldMap);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> ActivateVariant(Guid productId, Guid variantId, CancellationToken cancellationToken)
    {
        var result = await _catalog.ActivateVariantAsync(productId, variantId, cancellationToken);
        return RedirectAfterVariantStatusChange(productId, result, "Catalog_VariantActivated");
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> DeactivateVariant(Guid productId, Guid variantId, CancellationToken cancellationToken)
    {
        var result = await _catalog.DeactivateVariantAsync(productId, variantId, cancellationToken);
        return RedirectAfterVariantStatusChange(productId, result, "Catalog_VariantDeactivated");
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogCategories)]
    public async Task<IActionResult> Categories(CancellationToken cancellationToken)
    {
        var model = new CategoryListViewModel();
        await PopulateCategoriesAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogCategories)]
    public async Task<IActionResult> CreateCategory(Guid? parentCategoryId, CancellationToken cancellationToken)
    {
        var model = new CategoryListViewModel
        {
            NewParentCategoryId = parentCategoryId
        };
        await PopulateCategoriesAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogCategories)]
    public async Task<IActionResult> CreateCategory(CategoryListViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            await PopulateCategoriesAsync(model, cancellationToken);
            return View(nameof(CreateCategory), model);
        }

        var result = await _catalog.CreateCategoryAsync(
            model.NewCategoryName,
            model.NewParentCategoryId,
            cancellationToken);

        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Catalog_CategoryCreated"].Value;
            return RedirectToAction(nameof(Categories));
        }

        await PopulateCategoriesAsync(model, cancellationToken);
        AddMappedErrors(result.Errors, string.Empty, CategoryFieldMap);
        return View(nameof(CreateCategory), model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogCategories)]
    public async Task<IActionResult> EditCategory(Guid id, CancellationToken cancellationToken)
    {
        var categoriesResult = await _catalog.ListCategoriesAsync(cancellationToken);
        if (categoriesResult.Outcome != CatalogOutcome.Succeeded || categoriesResult.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(categoriesResult.Errors);
            return RedirectToAction(nameof(Categories));
        }

        var category = categoriesResult.Value.SingleOrDefault(candidate => candidate.Id == id);
        if (category is null)
        {
            return NotFound();
        }

        return View(new EditCategoryViewModel
        {
            CategoryId = category.Id,
            Name = category.Name,
            ParentCategoryName = category.ParentCategoryName
        });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogCategories)]
    public async Task<IActionResult> EditCategory(EditCategoryViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _catalog.UpdateCategoryNameAsync(model.CategoryId, model.Name, cancellationToken);
        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Catalog_CategoryUpdated"].Value;
            return RedirectToAction(nameof(Categories));
        }

        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        AddMappedErrors(result.Errors, string.Empty, EditCategoryFieldMap);
        return View(model);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogCategories)]
    public async Task<IActionResult> RenameCategory(Guid id, string? name, CancellationToken cancellationToken)
    {
        var result = await _catalog.UpdateCategoryNameAsync(id, name ?? string.Empty, cancellationToken);
        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Catalog_CategoryRenamed"].Value;
        }
        else if (result.Outcome == CatalogOutcome.NotFound)
        {
            TempData["Error"] = _localizer["Catalog_NotFound"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Categories));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.CatalogCategories)]
    public async Task<IActionResult> DeleteCategory(Guid id, CancellationToken cancellationToken)
    {
        var result = await _catalog.DeleteCategoryAsync(id, cancellationToken);
        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Catalog_CategoryDeleted"].Value;
        }
        else if (result.Outcome == CatalogOutcome.NotFound)
        {
            TempData["Error"] = _localizer["Catalog_Error_CategoryNotFound"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Categories));
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogBrands)]
    public async Task<IActionResult> Brands(CancellationToken cancellationToken)
    {
        var model = new BrandListViewModel();
        await PopulateBrandsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogBrands)]
    public IActionResult CreateBrand()
    {
        return View(new BrandListViewModel());
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogBrands)]
    public async Task<IActionResult> CreateBrand(BrandListViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            await PopulateBrandsAsync(model, cancellationToken);
            return View(nameof(CreateBrand), model);
        }

        var result = await _catalog.CreateBrandAsync(model.NewBrandName, cancellationToken);
        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Catalog_BrandCreated"].Value;
            return RedirectToAction(nameof(Brands));
        }

        await PopulateBrandsAsync(model, cancellationToken);
        AddMappedErrors(result.Errors, string.Empty, BrandFieldMap);
        return View(nameof(CreateBrand), model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogBrands)]
    public async Task<IActionResult> EditBrand(Guid id, CancellationToken cancellationToken)
    {
        var brandsResult = await _catalog.ListBrandsAsync(cancellationToken);
        if (brandsResult.Outcome != CatalogOutcome.Succeeded || brandsResult.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(brandsResult.Errors);
            return RedirectToAction(nameof(Brands));
        }

        var brand = brandsResult.Value.SingleOrDefault(candidate => candidate.Id == id);
        if (brand is null)
        {
            return NotFound();
        }

        return View(new EditBrandViewModel
        {
            BrandId = brand.Id,
            Name = brand.Name
        });
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogBrands)]
    public async Task<IActionResult> EditBrand(EditBrandViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _catalog.UpdateBrandNameAsync(model.BrandId, model.Name, cancellationToken);
        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Catalog_BrandUpdated"].Value;
            return RedirectToAction(nameof(Brands));
        }

        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        AddMappedErrors(result.Errors, string.Empty, EditBrandFieldMap);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.CatalogBrands)]
    public async Task<IActionResult> DeleteBrand(Guid id, CancellationToken cancellationToken)
    {
        var result = await _catalog.DeleteBrandAsync(id, cancellationToken);
        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Catalog_BrandDeleted"].Value;
        }
        else if (result.Outcome == CatalogOutcome.NotFound)
        {
            TempData["Error"] = _localizer["Catalog_Error_BrandNotFound"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Brands));
    }

    private async Task PopulateProductLookupsAsync(CreateProductViewModel model, CancellationToken cancellationToken)
    {
        var lookups = await LoadLookupsAsync(cancellationToken);
        model.Categories = lookups.Categories;
        model.Brands = lookups.Brands;

        var unitsResult = await _catalog.ListUnitsOfMeasureAsync(includeInactive: false, cancellationToken);
        model.Units = unitsResult.Outcome == CatalogOutcome.Succeeded ? (unitsResult.Value ?? []) : [];
    }

    private async Task PopulateProductLookupsAsync(EditProductViewModel model, CancellationToken cancellationToken)
    {
        var lookups = await LoadLookupsAsync(cancellationToken);
        model.Categories = lookups.Categories;
        model.Brands = lookups.Brands;
    }

    private async Task PopulateCategoriesAsync(CategoryListViewModel model, CancellationToken cancellationToken)
    {
        var result = await _catalog.ListCategoriesAsync(cancellationToken);
        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            model.Categories = result.Value ?? [];
        }
        else
        {
            AddMappedErrors(result.Errors, string.Empty, EmptyFieldMap);
        }
    }

    private async Task PopulateBrandsAsync(BrandListViewModel model, CancellationToken cancellationToken)
    {
        var result = await _catalog.ListBrandsAsync(cancellationToken);
        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            model.Brands = result.Value ?? [];
        }
        else
        {
            AddMappedErrors(result.Errors, string.Empty, EmptyFieldMap);
        }
    }

    private async Task<(IReadOnlyList<CatalogCategoryResult> Categories, IReadOnlyList<CatalogBrandResult> Brands)> LoadLookupsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<CatalogCategoryResult> categories = [];
        IReadOnlyList<CatalogBrandResult> brands = [];

        var categoryResult = await _catalog.ListCategoriesAsync(cancellationToken);
        if (categoryResult.Outcome == CatalogOutcome.Succeeded)
        {
            categories = categoryResult.Value ?? [];
        }
        else
        {
            AddMappedErrors(categoryResult.Errors, string.Empty, EmptyFieldMap);
        }

        var brandResult = await _catalog.ListBrandsAsync(cancellationToken);
        if (brandResult.Outcome == CatalogOutcome.Succeeded)
        {
            brands = brandResult.Value ?? [];
        }
        else
        {
            AddMappedErrors(brandResult.Errors, string.Empty, EmptyFieldMap);
        }

        return (categories, brands);
    }

    private async Task ReloadAddVariantContextAsync(AddVariantViewModel model, CancellationToken cancellationToken)
    {
        var product = await _catalog.GetProductAsync(model.ProductId, cancellationToken);
        if (product.Outcome == CatalogOutcome.Succeeded && product.Value is not null)
        {
            model.ProductName = product.Value.Name;
            model.ProductImagePath = product.Value.ImagePath;
        }

        var unitsResult = await _catalog.ListUnitsOfMeasureAsync(includeInactive: false, cancellationToken);
        model.Units = unitsResult.Outcome == CatalogOutcome.Succeeded ? (unitsResult.Value ?? []) : [];
    }

    private async Task ReloadVariantContextAsync(EditVariantViewModel model, CancellationToken cancellationToken)
    {
        var variant = await _catalog.GetVariantAsync(model.ProductId, model.VariantId, cancellationToken);
        if (variant.Outcome == CatalogOutcome.Succeeded && variant.Value is not null)
        {
            model.ProductName = variant.Value.ProductName;
            model.IsActive = variant.Value.IsActive;
        }
    }

    private IActionResult RedirectAfterProductStatusChange(Guid productId, CatalogResult result, string successKey)
    {
        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer[successKey].Value;
            return RedirectToAction(nameof(Details), new { id = productId });
        }

        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        TempData["Error"] = LocalizeFirstError(result.Errors);
        return RedirectToAction(nameof(Details), new { id = productId });
    }

    private IActionResult RedirectAfterVariantStatusChange(Guid productId, CatalogResult result, string successKey)
    {
        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer[successKey].Value;
            return RedirectToAction(nameof(Details), new { id = productId });
        }

        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        TempData["Error"] = LocalizeFirstError(result.Errors);
        return RedirectToAction(nameof(Details), new { id = productId });
    }

    private void AddMappedErrors(
        IReadOnlyList<CatalogError>? errors,
        string defaultKey,
        params IReadOnlyDictionary<string, string>[] fieldMaps)
    {
        if (errors is null || errors.Count == 0)
        {
            ModelState.AddModelError(defaultKey, _localizer["Catalog_OperationFailed"].Value);
            return;
        }

        foreach (var error in errors)
        {
            var key = ResolveFieldKey(error.Field, defaultKey, fieldMaps);
            ModelState.AddModelError(key, LocalizeError(error));
        }
    }

    private static string ResolveFieldKey(
        string? field,
        string defaultKey,
        IReadOnlyDictionary<string, string>[] fieldMaps)
    {
        if (string.IsNullOrWhiteSpace(field))
        {
            return defaultKey;
        }

        if (field.StartsWith("AdditionalVariants[", StringComparison.OrdinalIgnoreCase))
        {
            return field;
        }

        foreach (var map in fieldMaps)
        {
            if (map.TryGetValue(field, out var mapped))
            {
                return mapped;
            }
        }

        return defaultKey;
    }

    private string LocalizeFirstError(IReadOnlyList<CatalogError>? errors)
    {
        return errors is { Count: > 0 }
            ? LocalizeError(errors[0])
            : _localizer["Catalog_OperationFailed"].Value;
    }

    private string LocalizeError(CatalogError error)
    {
        return error.Code switch
        {
            "Required" => LocalizeRequired(error.Field),
            "ProductNameConflict" => _localizer["Catalog_Error_ProductNameConflict"].Value,
            "SkuConflict" => _localizer["Catalog_Error_SkuConflict"].Value,
            "DuplicateSku" => _localizer["Catalog_Error_DuplicateSku"].Value,
            "BarcodeConflict" => _localizer["Catalog_Error_BarcodeConflict"].Value,
            "DuplicateBarcode" => _localizer["Catalog_Error_DuplicateBarcode"].Value,
            "CategoryNameConflict" => _localizer["Catalog_Error_CategoryNameConflict"].Value,
            "BrandNameConflict" => _localizer["Catalog_Error_BrandNameConflict"].Value,
            "CategoryInUse" => _localizer["Catalog_Error_CategoryInUse"].Value,
            "CategoryHasSubcategories" => _localizer["Catalog_Error_CategoryHasSubcategories"].Value,
            "BrandInUse" => _localizer["Catalog_Error_BrandInUse"].Value,
            "InvalidBarcode" => _localizer["Catalog_Error_InvalidBarcode"].Value,
            "InvalidSellingPrice" => _localizer["Catalog_PriceNonNegative"].Value,
            "InvalidDefaultPurchasePrice" => _localizer["Catalog_PurchasePriceNonNegative"].Value,
            "InvalidVariant" => LocalizeVariantError(error.Message),
            "InvalidProduct" => _localizer["Catalog_Error_InvalidProduct"].Value,
            "InvalidCategory" => _localizer["Catalog_Error_InvalidCategory"].Value,
            "InvalidBrand" => _localizer["Catalog_Error_InvalidBrand"].Value,
            "ProductNotFound" => _localizer["Catalog_Error_ProductNotFound"].Value,
            "VariantNotFound" => _localizer["Catalog_Error_VariantNotFound"].Value,
            "CategoryNotFound" => _localizer["Catalog_Error_CategoryNotFound"].Value,
            "BrandNotFound" => _localizer["Catalog_Error_BrandNotFound"].Value,
            "CatalogConflict" => _localizer["Catalog_Error_Conflict"].Value,
            "UnitNameConflict" => _localizer["Catalog_Error_UnitNameConflict"].Value,
            "VariantUnitConflict" => _localizer["Catalog_Error_VariantUnitConflict"].Value,
            "BaseUnitAlreadyExists" => _localizer["Catalog_Error_BaseUnitAlreadyExists"].Value,
            "ConversionFactorLocked" => _localizer["Catalog_Error_ConversionFactorLocked"].Value,
            "CannotDeactivateBaseUnit" => _localizer["Catalog_Error_CannotDeactivateBaseUnit"].Value,
            "CannotDeleteBaseUnit" => _localizer["Catalog_VariantUnits_CannotDeleteBase"].Value,
            "VariantUnitInUse" => _localizer["Catalog_VariantUnits_CannotDeleteInUse"].Value,
            "UnitInUse" => _localizer["Catalog_Units_CannotDeleteInUse"].Value,
            "UnitCannotDeactivateInUse" => _localizer["Catalog_Units_CannotDeactivateInUse"].Value,
            "UnitFractionsInUse" => _localizer["Catalog_Units_CannotDisableFractionsInUse"].Value,
            "UnitNotFound" => _localizer["Catalog_Error_UnitNotFound"].Value,
            "InvalidUnit" => _localizer["Catalog_Error_InvalidUnit"].Value,
            "InvalidVariantUnit" => LocalizeVariantUnitError(error.Message),
            "CatalogPersistenceFailure" or "CatalogSearchFailure" => _localizer["Catalog_Error_Persistence"].Value,
            _ => _localizer["Catalog_Error_Validation"].Value
        };
    }

    private string LocalizeVariantUnitError(string? message)
    {
        if (!string.IsNullOrWhiteSpace(message))
        {
            if (message.Contains("conversion factor must be exactly 1", StringComparison.OrdinalIgnoreCase))
            {
                return _localizer["Catalog_Error_BaseUnitFactorMustBeOne"].Value;
            }

            if (message.Contains("greater than zero", StringComparison.OrdinalIgnoreCase))
            {
                return _localizer["Catalog_Error_ConversionFactorPositive"].Value;
            }

            if (message.Contains("negative", StringComparison.OrdinalIgnoreCase))
            {
                return _localizer["Catalog_PriceNonNegative"].Value;
            }
        }

        return _localizer["Catalog_Error_InvalidUnit"].Value;
    }

    private string LocalizeRequired(string? field)
    {
        return field switch
        {
            "Name" => _localizer["Catalog_NameRequired"].Value,
            "CategoryId" => _localizer["Catalog_CategoryRequired"].Value,
            "Sku" => _localizer["Catalog_SkuRequired"].Value,
            "SellingPrice" => _localizer["Catalog_PriceRequired"].Value,
            "BaseUnitId" => _localizer["Catalog_BaseUnitRequired"].Value,
            _ => _localizer["Catalog_Error_Required"].Value
        };
    }

    private string LocalizeVariantError(string? message)
    {
        if (!string.IsNullOrWhiteSpace(message))
        {
            if (message.Contains("two decimal", StringComparison.OrdinalIgnoreCase))
            {
                return _localizer["Catalog_PriceTwoDecimals"].Value;
            }

            if (message.Contains("negative", StringComparison.OrdinalIgnoreCase))
            {
                return _localizer["Catalog_PriceNonNegative"].Value;
            }

            if (message.Contains("SKU", StringComparison.OrdinalIgnoreCase)
                && message.Contains("required", StringComparison.OrdinalIgnoreCase))
            {
                return _localizer["Catalog_SkuRequired"].Value;
            }
        }

        return _localizer["Catalog_Error_InvalidVariant"].Value;
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogUnits)]
    public async Task<IActionResult> Units(bool includeInactive = true, CancellationToken cancellationToken = default)
    {
        var result = await _catalog.ListUnitsOfMeasureAsync(includeInactive, cancellationToken);
        var model = new UnitOfMeasureListViewModel
        {
            IncludeInactive = includeInactive,
            Units = result.Outcome == CatalogOutcome.Succeeded ? (result.Value ?? []) : []
        };

        if (result.Outcome != CatalogOutcome.Succeeded)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogUnits)]
    public IActionResult CreateUnit()
    {
        return View(new UnitOfMeasureListViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.CatalogUnits)]
    public async Task<IActionResult> CreateUnit(UnitOfMeasureListViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            return View(nameof(CreateUnit), model);
        }

        var result = await _catalog.CreateUnitOfMeasureAsync(new CreateUnitOfMeasureInput(
            model.NewName,
            NormalizeOptional(model.NewSymbol),
            model.NewAllowFractions), cancellationToken);

        if (result.Outcome == CatalogOutcome.Succeeded)
        {
            TempData["Success"] = _localizer["Catalog_Units_CreatedSuccess"].Value;
            return RedirectToAction(nameof(Units));
        }

        AddUnitErrors(result.Errors, UnitFieldMap);
        return View(nameof(CreateUnit), model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.CatalogUnits)]
    public async Task<IActionResult> ToggleUnitStatus(Guid id, bool activate, CancellationToken cancellationToken = default)
    {
        var result = activate
            ? await _catalog.ActivateUnitOfMeasureAsync(id, cancellationToken)
            : await _catalog.DeactivateUnitOfMeasureAsync(id, cancellationToken);

        if (result.Outcome != CatalogOutcome.Succeeded)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Units));
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogUnits)]
    public async Task<IActionResult> EditUnit(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _catalog.GetUnitOfMeasureAsync(id, cancellationToken);
        if (result.Outcome == CatalogOutcome.NotFound || result.Value is null)
        {
            return NotFound();
        }

        var unit = result.Value;
        return View(new EditUnitOfMeasureViewModel
        {
            UnitOfMeasureId = unit.Id,
            Name = unit.Name,
            Symbol = unit.Symbol,
            AllowFractions = unit.AllowFractions
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.CatalogUnits)]
    public async Task<IActionResult> EditUnit(EditUnitOfMeasureViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _catalog.UpdateUnitOfMeasureAsync(new UpdateUnitOfMeasureInput(
            model.UnitOfMeasureId,
            model.Name,
            NormalizeOptional(model.Symbol),
            model.AllowFractions), cancellationToken);

        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        if (result.Outcome != CatalogOutcome.Succeeded)
        {
            AddUnitErrors(result.Errors, EditUnitFieldMap);
            return View(model);
        }

        TempData["Success"] = _localizer["Catalog_Units_UpdatedSuccess"].Value;
        return RedirectToAction(nameof(Units));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.CatalogUnits)]
    public async Task<IActionResult> DeleteUnit(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _catalog.DeleteUnitOfMeasureAsync(id, cancellationToken);
        if (result.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        if (result.Outcome == CatalogOutcome.Conflict && result.Errors?.Any(e => e.Code == "UnitInUse") == true)
        {
            TempData["Error"] = _localizer["Catalog_Units_CannotDeleteInUse"].Value;
        }
        else if (result.Outcome != CatalogOutcome.Succeeded)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }
        else
        {
            TempData["Success"] = _localizer["Catalog_Units_DeletedSuccess"].Value;
        }

        return RedirectToAction(nameof(Units));
    }

    private void AddUnitErrors(
        IReadOnlyList<CatalogError>? errors,
        IReadOnlyDictionary<string, string> fieldMap)
    {
        if (errors is null || errors.Count == 0)
        {
            ModelState.AddModelError(string.Empty, _localizer["Catalog_OperationFailed"].Value);
            return;
        }

        foreach (var error in errors)
        {
            var key = ResolveFieldKey(error.Field, string.Empty, [fieldMap]);
            var message = error.Code == "Required" && string.Equals(error.Field, "Name", StringComparison.OrdinalIgnoreCase)
                ? _localizer["Catalog_UnitNameRequired"].Value
                : LocalizeError(error);
            ModelState.AddModelError(key, message);
        }
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> VariantUnits(Guid productId, Guid variantId, CancellationToken cancellationToken = default)
    {
        var variantResult = await _catalog.GetVariantAsync(productId, variantId, cancellationToken);
        if (variantResult.Outcome == CatalogOutcome.NotFound || variantResult.Value is null)
        {
            return NotFound();
        }

        var variant = variantResult.Value;
        var assigned = await _catalog.ListVariantUnitsAsync(variantId, includeInactive: true, cancellationToken);
        var available = await _catalog.ListUnitsOfMeasureAsync(includeInactive: false, cancellationToken);

        var model = new VariantUnitsViewModel
        {
            ProductId = variant.ProductId,
            ProductName = variant.ProductName,
            ProductVariantId = variant.Id,
            Sku = variant.Sku,
            BaseSellingPrice = variant.SellingPrice,
            NewSellingPrice = variant.SellingPrice,
            AssignedUnits = assigned.Outcome == CatalogOutcome.Succeeded ? (assigned.Value ?? []) : [],
            AvailableUnits = available.Outcome == CatalogOutcome.Succeeded ? (available.Value ?? []) : []
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> AddVariantUnit(VariantUnitsViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        var result = await _catalog.AddVariantUnitAsync(new CreateProductVariantUnitInput(
            model.ProductVariantId,
            model.NewUnitOfMeasureId,
            model.NewConversionFactor,
            model.NewSellingPrice,
            model.NewBarcode,
            model.NewIsBaseUnit,
            model.NewIsDefaultSalesUnit,
            model.NewIsDefaultPurchaseUnit), cancellationToken);

        if (result.Outcome != CatalogOutcome.Succeeded)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }
        else
        {
            TempData["Success"] = _localizer["Catalog_VariantUnits_AddedSuccess"].Value;
        }

        return RedirectToAction(nameof(VariantUnits), new { productId = model.ProductId, variantId = model.ProductVariantId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> EditVariantUnit(EditVariantUnitViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        var result = await _catalog.UpdateVariantUnitAsync(new UpdateProductVariantUnitInput(
            model.VariantUnitId,
            model.ConversionFactor,
            model.SellingPrice,
            model.Barcode,
            model.IsDefaultSalesUnit,
            model.IsDefaultPurchaseUnit), cancellationToken);

        if (result.Outcome != CatalogOutcome.Succeeded)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }
        else
        {
            TempData["Success"] = _localizer["Catalog_VariantUnits_UpdatedSuccess"].Value;
        }

        return RedirectToAction(nameof(VariantUnits), new { productId = model.ProductId, variantId = model.ProductVariantId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> DeleteVariantUnit(
        Guid productId,
        Guid variantId,
        Guid variantUnitId,
        CancellationToken cancellationToken = default)
    {
        var result = await _catalog.DeleteVariantUnitAsync(variantUnitId, cancellationToken);
        if (result.Outcome != CatalogOutcome.Succeeded)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }
        else
        {
            TempData["Success"] = _localizer["Catalog_VariantUnits_DeletedSuccess"].Value;
        }

        return RedirectToAction(nameof(VariantUnits), new { productId, variantId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> ToggleVariantUnitStatus(
        Guid productId,
        Guid variantId,
        Guid variantUnitId,
        bool activate,
        CancellationToken cancellationToken = default)
    {
        var result = activate
            ? await _catalog.ActivateVariantUnitAsync(variantUnitId, cancellationToken)
            : await _catalog.DeactivateVariantUnitAsync(variantUnitId, cancellationToken);

        if (result.Outcome != CatalogOutcome.Succeeded)
        {
            TempData["Error"] = result.Errors?.FirstOrDefault()?.Message ?? LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(VariantUnits), new { productId, variantId });
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> PrintLabels(
        Guid productId,
        Guid? variantId = null,
        Guid? variantUnitId = null,
        CancellationToken cancellationToken = default)
    {
        var productResult = await _catalog.GetProductAsync(productId, cancellationToken);
        if (productResult.Outcome == CatalogOutcome.NotFound)
        {
            return NotFound();
        }

        if (productResult.Outcome != CatalogOutcome.Succeeded || productResult.Value is null)
        {
            TempData["Error"] = LocalizeFirstError(productResult.Errors);
            return RedirectToAction(nameof(Index));
        }

        var product = productResult.Value;
        var items = new List<BarcodeLabelItemViewModel>();
        var variants = variantId.HasValue
            ? product.Variants.Where(v => v.Id == variantId.Value).ToList()
            : product.Variants.ToList();

        if (variantId.HasValue && variants.Count == 0)
        {
            return NotFound();
        }

        foreach (var variant in variants)
        {
            var unitsResult = await _catalog.ListVariantUnitsAsync(variant.Id, includeInactive: false, cancellationToken);
            var activeUnits = unitsResult.Outcome == CatalogOutcome.Succeeded
                ? (unitsResult.Value ?? [])
                : [];

            var baseUnit = activeUnits.FirstOrDefault(u => u.IsBaseUnit);
            var variantCode = !string.IsNullOrWhiteSpace(variant.Barcode) ? variant.Barcode.Trim() : variant.Sku;
            var hasVariantBarcode = !string.IsNullOrWhiteSpace(variant.Barcode);

            if (!variantUnitId.HasValue || (baseUnit is not null && baseUnit.Id == variantUnitId.Value))
            {
                items.Add(new BarcodeLabelItemViewModel
                {
                    VariantId = variant.Id,
                    VariantUnitId = baseUnit?.Id,
                    ProductName = product.Name,
                    Sku = variant.Sku,
                    CodeToEncode = !string.IsNullOrWhiteSpace(baseUnit?.Barcode) ? baseUnit.Barcode.Trim() : variantCode,
                    UsesBarcode = hasVariantBarcode || !string.IsNullOrWhiteSpace(baseUnit?.Barcode),
                    Size = variant.Size,
                    Color = variant.Color,
                    UnitName = baseUnit?.UnitName,
                    SellingPrice = baseUnit?.SellingPrice ?? variant.SellingPrice,
                    IsActive = product.IsActive && variant.IsActive,
                    Copies = variantUnitId.HasValue
                        ? (baseUnit is not null && baseUnit.Id == variantUnitId.Value ? 1 : 0)
                        : (variant.IsActive ? 1 : 0)
                });
            }

            foreach (var unit in activeUnits.Where(u => !u.IsBaseUnit))
            {
                if (variantUnitId.HasValue && unit.Id != variantUnitId.Value)
                {
                    continue;
                }

                var unitHasBarcode = !string.IsNullOrWhiteSpace(unit.Barcode);
                if (!variantUnitId.HasValue && !unitHasBarcode)
                {
                    continue;
                }

                items.Add(new BarcodeLabelItemViewModel
                {
                    VariantId = variant.Id,
                    VariantUnitId = unit.Id,
                    ProductName = product.Name,
                    Sku = variant.Sku,
                    CodeToEncode = unitHasBarcode ? unit.Barcode!.Trim() : variantCode,
                    UsesBarcode = unitHasBarcode || hasVariantBarcode,
                    Size = variant.Size,
                    Color = variant.Color,
                    UnitName = unit.UnitName,
                    SellingPrice = unit.SellingPrice,
                    IsActive = product.IsActive && variant.IsActive && unit.IsActive,
                    Copies = variantUnitId.HasValue ? 1 : 0
                });
            }
        }

        if (variantUnitId.HasValue && items.Count == 0)
        {
            return NotFound();
        }

        return View(new PrintBarcodeLabelsViewModel
        {
            ProductId = product.Id,
            ProductName = product.Name,
            SelectedVariantId = variantId,
            SelectedVariantUnitId = variantUnitId,
            Items = items
        });
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public IActionResult ImportProducts()
    {
        return View(new ImportProductsViewModel());
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> DownloadImportTemplate(CancellationToken cancellationToken = default)
    {
        var categoriesResult = await _catalog.ListCategoriesAsync(cancellationToken);
        var brandsResult = await _catalog.ListBrandsAsync(cancellationToken);
        var unitsResult = await _catalog.ListUnitsOfMeasureAsync(includeInactive: false, cancellationToken);

        var isArabic = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
            .Equals("ar", StringComparison.OrdinalIgnoreCase);

        var bytes = _excelService.BuildTemplate(
            isArabic,
            categoriesResult.Outcome == CatalogOutcome.Succeeded ? (categoriesResult.Value ?? []) : [],
            brandsResult.Outcome == CatalogOutcome.Succeeded ? (brandsResult.Value ?? []) : [],
            unitsResult.Outcome == CatalogOutcome.Succeeded ? (unitsResult.Value ?? []) : []);

        var fileName = isArabic ? "قالب_استيراد_المنتجات.xlsx" : "product_import_template.xlsx";
        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    [HttpPost]
    [HasScreenPermission(ScreenPermissions.CatalogProducts)]
    public async Task<IActionResult> ImportProducts(ImportProductsViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (model.ExcelFile is null || model.ExcelFile.Length == 0)
        {
            ModelState.AddModelError(nameof(model.ExcelFile), _localizer["Catalog_Import_FileRequired"].Value);
            return View(model);
        }

        ProductSpreadsheetParseResult parseResult;
        await using (var stream = model.ExcelFile.OpenReadStream())
        {
            parseResult = _excelService.Parse(stream, model.ExcelFile.FileName);
        }

        if (!parseResult.Succeeded)
        {
            ModelState.AddModelError(
                nameof(model.ExcelFile),
                _localizer[parseResult.ErrorKey ?? "Catalog_Import_InvalidFile"].Value);
            return View(model);
        }

        var report = await _productImport.ImportAsync(parseResult.Rows, cancellationToken);
        model.Report = new ProductImportReportViewModel
        {
            TotalRows = report.TotalRows,
            SucceededRows = report.SucceededRows,
            FailedRows = report.FailedRows,
            CreatedProductsCount = report.CreatedProductsCount,
            UpdatedProductsCount = report.UpdatedProductsCount,
            Rows = report.Rows.Select(r => new ProductImportRowViewModel
            {
                RowNumber = r.RowNumber,
                ProductName = r.ProductName,
                Category = r.Category,
                Brand = r.Brand,
                BaseUnit = r.BaseUnit,
                SellingPrice = r.SellingPrice,
                Barcode = r.Barcode,
                Size = r.Size,
                Color = r.Color,
                Succeeded = r.Succeeded,
                CreatedProductId = r.CreatedProductId,
                GeneratedSku = r.GeneratedSku,
                AddedToExistingProduct = r.AddedToExistingProduct,
                FailureReasons = r.Errors.Select(LocalizeImportError).ToList()
            }).ToList()
        };

        return View(model);
    }

    private string LocalizeImportError(ProductImportErrorDetail error)
    {
        var key = error.Code switch
        {
            "LoadLookupsFailed" => "Catalog_Import_Err_LoadLookupsFailed",
            "ProductNameRequired" => "Catalog_Import_Err_ProductNameRequired",
            "ProductNameTooLong" => "Catalog_Import_Err_ProductNameTooLong",
            "CategoryRequired" => "Catalog_Import_Err_CategoryRequired",
            "CategoryNotFound" => "Catalog_Import_Err_CategoryNotFound",
            "CategoryAmbiguous" => "Catalog_Import_Err_CategoryAmbiguous",
            "BrandNotFound" => "Catalog_Import_Err_BrandNotFound",
            "BaseUnitRequired" => "Catalog_Import_Err_BaseUnitRequired",
            "BaseUnitNotFound" => "Catalog_Import_Err_BaseUnitNotFound",
            "BaseUnitInactive" => "Catalog_Import_Err_BaseUnitInactive",
            "SellingPriceRequired" => "Catalog_Import_Err_SellingPriceRequired",
            "SellingPriceInvalid" => "Catalog_Import_Err_SellingPriceInvalid",
            "SellingPriceNegative" => "Catalog_Import_Err_SellingPriceNegative",
            "SellingPricePrecision" => "Catalog_Import_Err_SellingPricePrecision",
            "PurchasePriceInvalid" => "Catalog_Import_Err_PurchasePriceInvalid",
            "PurchasePriceNegative" => "Catalog_Import_Err_PurchasePriceNegative",
            "PurchasePricePrecision" => "Catalog_Import_Err_PurchasePricePrecision",
            "BarcodeTooLong" => "Catalog_Import_Err_BarcodeTooLong",
            "DuplicateBarcodeInFile" => "Catalog_Import_Err_DuplicateBarcodeInFile",
            "SizeTooLong" => "Catalog_Import_Err_SizeTooLong",
            "ColorTooLong" => "Catalog_Import_Err_ColorTooLong",
            "ProductNameConflict" => "Catalog_Import_Err_ProductNameConflict",
            "ProductNameMismatchCategory" => "Catalog_Import_Err_ProductNameMismatchCategory",
            "ProductNameMismatchBrand" => "Catalog_Import_Err_ProductNameMismatchBrand",
            "ProductNameMismatchBoth" => "Catalog_Import_Err_ProductNameMismatchBoth",
            "ProductNameConflictInFile" => "Catalog_Import_Err_ProductNameConflictInFile",
            "BarcodeConflict" or "DuplicateBarcode" => "Catalog_Import_Err_BarcodeConflict",
            "SkuConflict" or "DuplicateSku" => "Catalog_Import_Err_SkuConflict",
            _ => "Catalog_Import_Err_PersistenceFailed"
        };

        if (error.Argument is not null && error.SecondaryArgument is not null)
        {
            return _localizer[key, error.Argument, error.SecondaryArgument].Value;
        }

        return error.Argument is not null
            ? _localizer[key, error.Argument].Value
            : _localizer[key].Value;
    }
}
