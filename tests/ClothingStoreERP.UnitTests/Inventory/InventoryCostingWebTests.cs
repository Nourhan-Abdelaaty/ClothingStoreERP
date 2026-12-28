using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Security.Claims;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Web.Controllers;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.UnitTests.Inventory;

public sealed class InventoryCostingWebTests
{
    private const string AdminId = "admin-user-1";

    private static (InventoryController Controller, FakeInventoryUseCases Inventory, IStringLocalizer<SharedResource> Localizer) CreateController()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        var provider = services.BuildServiceProvider();
        var localizer = provider.GetRequiredService<IStringLocalizer<SharedResource>>();
        var inventory = new FakeInventoryUseCases();
        var catalog = new FakeCatalogUseCases();
        var controller = new InventoryController(inventory, catalog, localizer);

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, AdminId),
                    new Claim(ClaimTypes.Name, "admin"),
                    new Claim(ClaimTypes.Role, "Admin")
                ],
                "Test",
                ClaimTypes.Name,
                ClaimTypes.Role))
        };

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new InMemoryTempDataProvider());
        return (controller, inventory, localizer);
    }

    [Fact]
    public void InventoryControllerPreservesAdminOnlyPolicyAndUsesApplicationContractsOnly()
    {
        var type = typeof(InventoryController);
        var authorize = type.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authorize);
        Assert.NotNull(type.GetMethod(nameof(InventoryController.Index))!.GetCustomAttribute<ClothingStoreERP.Web.Authentication.HasScreenPermissionAttribute>());

        var ctor = Assert.Single(type.GetConstructors());
        Assert.Equal(
            [typeof(IInventoryUseCases), typeof(ICatalogUseCases), typeof(IStringLocalizer<SharedResource>)],
            ctor.GetParameters().Select(p => p.ParameterType).ToArray());

        var programCs = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "ClothingStoreERP.Web", "Program.cs"));
        Assert.Contains("AutoValidateAntiforgeryTokenAttribute", programCs);
    }

    [Fact]
    public void ManualAdjustmentValidationEnforcesTotalValueOnIncreaseAndCategoryOnDecrease()
    {
        var missingIncreaseValue = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Direction = StockMovementDirection.Increase,
            Quantity = 5m,
            TotalValue = null,
            Reason = "Found stock"
        };
        Assert.Contains(
            Validate(missingIncreaseValue),
            r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.TotalValue))
                 && r.ErrorMessage == nameof(SharedResource.Inventory_Error_CostBasisRequired));

        var negativeIncreaseValue = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Direction = StockMovementDirection.Increase,
            Quantity = 5m,
            TotalValue = -1m,
            Reason = "Found stock"
        };
        Assert.Contains(Validate(negativeIncreaseValue), r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.TotalValue)));

        var excessScaleIncreaseValue = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Direction = StockMovementDirection.Increase,
            Quantity = 5m,
            TotalValue = 10.123m,
            Reason = "Found stock"
        };
        Assert.Contains(Validate(excessScaleIncreaseValue), r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.TotalValue)));

        var aboveMaxIncreaseValue = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Direction = StockMovementDirection.Increase,
            Quantity = 5m,
            TotalValue = MoneyValidation.MaxValue + 0.01m,
            Reason = "Found stock"
        };
        Assert.Contains(Validate(aboveMaxIncreaseValue), r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.TotalValue)));

        var validIncrease = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Direction = StockMovementDirection.Increase,
            Quantity = 5m,
            TotalValue = 450.25m,
            Reason = "Found stock"
        };
        Assert.Empty(Validate(validIncrease));

        var defaultDecrease = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Direction = StockMovementDirection.Decrease,
            Quantity = 2m,
            TotalValue = null,
            Reason = "Missing stock"
        };
        Assert.Equal(AdjustmentCategory.Shortage, defaultDecrease.AdjustmentCategory);
        Assert.Empty(Validate(defaultDecrease));

        var writeOffDecrease = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Direction = StockMovementDirection.Decrease,
            Quantity = 2m,
            AdjustmentCategory = AdjustmentCategory.WriteOff,
            Reason = "Damaged stock"
        };
        Assert.Empty(Validate(writeOffDecrease));

        var invalidCategoryDecrease = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Direction = StockMovementDirection.Decrease,
            Quantity = 2m,
            AdjustmentCategory = (AdjustmentCategory)99,
            Reason = "Invalid"
        };
        Assert.Contains(
            Validate(invalidCategoryDecrease),
            r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.AdjustmentCategory))
                 && r.ErrorMessage == nameof(SharedResource.Inventory_Error_InvalidAdjustmentCategory));
    }

    [Fact]
    public void OpeningBalanceValidationRequiresValidTotalValueOnEveryPopulatedLine()
    {
        var variantId = Guid.NewGuid();

        var onlyTotalValue = new CreateOpeningBalanceViewModel
        {
            Lines = [new() { TotalValue = 250m }]
        };
        var onlyTotalValueErrors = Validate(onlyTotalValue);
        Assert.Contains(onlyTotalValueErrors, r => r.MemberNames.Contains("Lines[0].ProductVariantId"));
        Assert.Contains(onlyTotalValueErrors, r => r.MemberNames.Contains("Lines[0].Quantity"));

        var missingTotalValue = new CreateOpeningBalanceViewModel
        {
            Lines = [new() { ProductVariantId = variantId, Quantity = 10m, TotalValue = null }]
        };
        Assert.Contains(
            Validate(missingTotalValue),
            r => r.MemberNames.Contains("Lines[0].TotalValue")
                 && (r.ErrorMessage == nameof(SharedResource.Inventory_Error_CostBasisRequired)
                     || !string.IsNullOrWhiteSpace(r.ErrorMessage)));

        var invalidTotalValue = new CreateOpeningBalanceViewModel
        {
            Lines = [new() { ProductVariantId = variantId, Quantity = 10m, TotalValue = 12.345m }]
        };
        Assert.Contains(Validate(invalidTotalValue), r => r.MemberNames.Contains("Lines[0].TotalValue"));

        var negativeTotalValue = new CreateOpeningBalanceViewModel
        {
            Lines = [new() { ProductVariantId = variantId, Quantity = 10m, TotalValue = -5m }]
        };
        Assert.Contains(Validate(negativeTotalValue), r => r.MemberNames.Contains("Lines[0].TotalValue"));

        var valid = new CreateOpeningBalanceViewModel
        {
            Lines = [new() { ProductVariantId = variantId, Quantity = 10m, TotalValue = 800.00m }]
        };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void StocktakeCountLineValidationEnforcesOptionalNonNegativeTwoDecimalTotalValue()
    {
        var variantId = Guid.NewGuid();
        Assert.Empty(Validate(new StocktakeCountLineViewModel { ProductVariantId = variantId, PhysicalQuantity = 4m, TotalValue = null }));
        Assert.Empty(Validate(new StocktakeCountLineViewModel { ProductVariantId = variantId, PhysicalQuantity = 4m, TotalValue = 0m }));
        Assert.Empty(Validate(new StocktakeCountLineViewModel { ProductVariantId = variantId, PhysicalQuantity = 4m, TotalValue = 320.75m }));

        Assert.Contains(
            Validate(new StocktakeCountLineViewModel { ProductVariantId = variantId, PhysicalQuantity = 4m, TotalValue = -0.01m }),
            r => r.MemberNames.Contains(nameof(StocktakeCountLineViewModel.TotalValue)));

        Assert.Contains(
            Validate(new StocktakeCountLineViewModel { ProductVariantId = variantId, PhysicalQuantity = 4m, TotalValue = 1.234m }),
            r => r.MemberNames.Contains(nameof(StocktakeCountLineViewModel.TotalValue)));

        Assert.Contains(
            Validate(new StocktakeCountLineViewModel { ProductVariantId = variantId, PhysicalQuantity = 4m, TotalValue = MoneyValidation.MaxValue + 1m }),
            r => r.MemberNames.Contains(nameof(StocktakeCountLineViewModel.TotalValue)));
    }

    [Fact]
    public async Task AdjustPostForwardsTotalValueForIncreaseAndCategoryForDecrease()
    {
        var (controller, inventory, _) = CreateController();
        var variantId = Guid.NewGuid();

        var increaseResult = await controller.Adjust(
            new ManualAdjustmentViewModel
            {
                ProductVariantId = variantId,
                Direction = StockMovementDirection.Increase,
                Quantity = 5m,
                TotalValue = 450.00m,
                AdjustmentCategory = AdjustmentCategory.WriteOff, // must be cleared for Increase
                Reason = "Found stock"
            },
            CancellationToken.None);

        var increaseRedirect = Assert.IsType<RedirectToActionResult>(increaseResult);
        Assert.Equal(nameof(InventoryController.Movements), increaseRedirect.ActionName);
        Assert.NotNull(inventory.LastManualAdjustment);
        Assert.Equal(450.00m, inventory.LastManualAdjustment!.TotalValue);
        Assert.Null(inventory.LastManualAdjustment.AdjustmentCategory);

        var decreaseResult = await controller.Adjust(
            new ManualAdjustmentViewModel
            {
                ProductVariantId = variantId,
                Direction = StockMovementDirection.Decrease,
                Quantity = 2m,
                TotalValue = 999.00m, // must be cleared for Decrease
                AdjustmentCategory = AdjustmentCategory.WriteOff,
                Reason = "Damaged goods"
            },
            CancellationToken.None);

        Assert.IsType<RedirectToActionResult>(decreaseResult);
        Assert.NotNull(inventory.LastManualAdjustment);
        Assert.Null(inventory.LastManualAdjustment!.TotalValue);
        Assert.Equal(AdjustmentCategory.WriteOff, inventory.LastManualAdjustment.AdjustmentCategory);
    }

    [Fact]
    public async Task AdjustPostDoesNotCallUseCaseWhenModelStateInvalidAndLocalizesCostStateConflict()
    {
        var (controller, inventory, _) = CreateController();
        controller.ModelState.AddModelError(nameof(ManualAdjustmentViewModel.TotalValue), "Required");

        var invalidView = await controller.Adjust(
            new ManualAdjustmentViewModel
            {
                ProductVariantId = Guid.NewGuid(),
                Direction = StockMovementDirection.Increase,
                Quantity = 1m,
                Reason = "Test"
            },
            CancellationToken.None);

        Assert.IsType<ViewResult>(invalidView);
        Assert.Null(inventory.LastManualAdjustment);

        controller.ModelState.Clear();
        inventory.ManualAdjustmentResult = InventoryResult<Guid>.Conflict(
            "InvalidInventoryCostState",
            nameof(ManualAdjustmentInput.Quantity),
            "Uncosted stock");

        var conflictView = await controller.Adjust(
            new ManualAdjustmentViewModel
            {
                ProductVariantId = Guid.NewGuid(),
                Direction = StockMovementDirection.Decrease,
                Quantity = 1m,
                Reason = "Shortage"
            },
            CancellationToken.None);

        Assert.IsType<ViewResult>(conflictView);
        Assert.False(controller.ModelState.IsValid);
        var error = Assert.Single(controller.ModelState.Values.SelectMany(v => v.Errors));
        Assert.NotEqual("Uncosted stock", error.ErrorMessage);
        Assert.DoesNotContain("Inventory_Error_", error.ErrorMessage);
    }

    [Fact]
    public async Task CreateOpeningBalanceAndSaveStocktakeCountsForwardTotalValueAndPostLocalizesCostBasisRequired()
    {
        var (controller, inventory, _) = CreateController();
        var variantId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        var obResult = await controller.CreateOpeningBalance(
            new CreateOpeningBalanceViewModel
            {
                Lines =
                [
                    new() { ProductVariantId = variantId, Quantity = 10m, TotalValue = 800.00m }
                ]
            },
            CancellationToken.None);

        var obRedirect = Assert.IsType<RedirectToActionResult>(obResult);
        Assert.Equal(nameof(InventoryController.OpeningBalanceDetails), obRedirect.ActionName);
        Assert.NotNull(inventory.LastOpeningBalance);
        var obLine = Assert.Single(inventory.LastOpeningBalance!.Lines);
        Assert.Equal(800.00m, obLine.TotalValue);

        var saveResult = await controller.SaveStocktakeCounts(
            new SaveStocktakeCountsViewModel
            {
                SessionId = sessionId,
                Lines =
                [
                    new() { ProductVariantId = variantId, PhysicalQuantity = 3m, TotalValue = 240.00m, Notes = "Zero stock found" }
                ]
            },
            CancellationToken.None);

        var saveRedirect = Assert.IsType<RedirectToActionResult>(saveResult);
        Assert.Equal(nameof(InventoryController.StocktakeDetails), saveRedirect.ActionName);
        Assert.NotNull(inventory.LastStocktakeCounts);
        var stLine = Assert.Single(inventory.LastStocktakeCounts!.Lines);
        Assert.Equal(240.00m, stLine.TotalValue);

        inventory.PostStocktakeResult = InventoryResult.Validation(
            new InventoryError("CostBasisRequired", "TotalValue", "Missing cost", "SKU-ZERO-1"));

        var postResult = await controller.PostStocktake(sessionId, CancellationToken.None);
        Assert.IsType<RedirectToActionResult>(postResult);
        var errorText = Assert.IsType<string>(controller.TempData["Error"]);
        Assert.Contains("SKU-ZERO-1", errorText);
        Assert.DoesNotContain("Inventory_Error_", errorText);
    }

    [Fact]
    public void InventoryViewsAndJsExposeOnlyApprovedCostingInputsWithoutDuplicatingMwacMath()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "ClothingStoreERP.Web");

        var openingBalanceView = File.ReadAllText(Path.Combine(webRoot, "Views", "Inventory", "CreateOpeningBalance.cshtml"));
        Assert.Contains("name=\"Lines[@i].TotalValue\"", openingBalanceView);
        Assert.Contains("value=\"Lines[@i].TotalValue\"", openingBalanceView);
        Assert.Contains("name=\"Lines[__index__].TotalValue\"", openingBalanceView);
        Assert.Contains("value=\"Lines[__index__].TotalValue\"", openingBalanceView);
        Assert.Contains("step=\"0.01\"", openingBalanceView);
        Assert.Contains("dir=\"ltr\"", openingBalanceView);

        var adjustView = File.ReadAllText(Path.Combine(webRoot, "Views", "Inventory", "Adjust.cshtml"));
        Assert.Contains("data-adjust-direction-select", adjustView);
        Assert.Contains("asp-for=\"TotalValue\"", adjustView);
        Assert.Contains("asp-for=\"AdjustmentCategory\"", adjustView);
        Assert.Contains("AdjustmentCategory.Shortage", adjustView);
        Assert.Contains("AdjustmentCategory.WriteOff", adjustView);
        Assert.DoesNotContain("name=\"__Invariant\"", adjustView);

        var stocktakeView = File.ReadAllText(Path.Combine(webRoot, "Views", "Inventory", "StocktakeDetails.cshtml"));
        var zeroStockGuardIndex = stocktakeView.IndexOf("if (line.SystemQuantitySnapshot == 0m)", StringComparison.Ordinal);
        var totalValueInputIndex = stocktakeView.IndexOf("name=\"Lines[@i].TotalValue\"", StringComparison.Ordinal);
        var elseBranchIndex = stocktakeView.IndexOf("Localizer[\"Inventory_CostFromMwac\"]", StringComparison.Ordinal);
        Assert.True(zeroStockGuardIndex >= 0, "Expected SystemQuantitySnapshot == 0m guard.");
        Assert.True(totalValueInputIndex > zeroStockGuardIndex && totalValueInputIndex < elseBranchIndex,
            "TotalValue input must only be rendered inside the zero-stock branch.");
        Assert.Contains("value=\"Lines[@i].TotalValue\"", stocktakeView);
        Assert.Contains("step=\"0.01\"", stocktakeView);
        Assert.Contains("dir=\"ltr\"", stocktakeView);

        var inventoryJs = File.ReadAllText(Path.Combine(webRoot, "wwwroot", "js", "inventory.js"));
        Assert.Contains("data-adjust-direction-select", inventoryJs);
        Assert.Contains("data-st-total-value-input", inventoryJs);
        Assert.Contains("sysQty === 0 && physQty > 0", inventoryJs);
        Assert.Contains("data-ob-unit-cost", inventoryJs);
        Assert.DoesNotContain("mwac", inventoryJs, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("ar-EG")]
    public void AllNewInventoryCostingLocalizationKeysResolveInBothCultures(string cultureName)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        var provider = services.BuildServiceProvider();
        var localizer = provider.GetRequiredService<IStringLocalizer<SharedResource>>();

        string[] keys =
        [
            "Inventory_UnitCost",
            "Inventory_Error_InvalidUnitCost",
            "Inventory_Error_CutoverDateNotConfigured",
            "Inventory_Error_OpeningBalanceOwnedByAccounting",
            "Inventory_Error_OpeningBalanceNotAllowedAfterCutover",
            "Inventory_TotalValue",
            "Inventory_TotalValueHint",
            "Inventory_AdjustmentCategory",
            "Inventory_AdjustmentCategory_Shortage",
            "Inventory_AdjustmentCategory_WriteOff",
            "Inventory_AdjustmentCategoryHint",
            "Inventory_CostFromMwac",
            "Inventory_Error_CostBasisRequired",
            "Inventory_Error_CostBasisRequiredForSku",
            "Inventory_Error_InvalidTotalValue",
            "Inventory_Error_InvalidAdjustmentCategory",
            "Inventory_Error_InvalidInventoryCostState",
            "Inventory_Error_InventoryValueWouldBecomeNegative",
            "Inventory_Error_OriginalCostUnavailable"
        ];

        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            foreach (var key in keys)
            {
                var value = localizer[key];
                Assert.False(value.ResourceNotFound, $"Missing resource '{key}' for culture '{cultureName}'.");
                Assert.False(string.IsNullOrWhiteSpace(value.Value), $"Empty resource '{key}' for culture '{cultureName}'.");
                Assert.NotEqual(key, value.Value);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }

    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();
        var context = new ValidationContext(model);
        Validator.TryValidateObject(model, context, results, validateAllProperties: true);
        return results;
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "src", "ClothingStoreERP.Web")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing src/ClothingStoreERP.Web.");
    }

    private sealed class InMemoryTempDataProvider : ITempDataProvider
    {
        private readonly Dictionary<string, object?> _store = new(StringComparer.OrdinalIgnoreCase);
        public IDictionary<string, object?> LoadTempData(HttpContext context) => new Dictionary<string, object?>(_store, StringComparer.OrdinalIgnoreCase);
        public void SaveTempData(HttpContext context, IDictionary<string, object?> values)
        {
            _store.Clear();
            foreach (var (k, v) in values)
            {
                _store[k] = v;
            }
        }
    }

    private sealed class FakeInventoryUseCases : IInventoryUseCases
    {
        public ManualAdjustmentInput? LastManualAdjustment { get; private set; }
        public CreateOpeningBalanceBatchInput? LastOpeningBalance { get; private set; }
        public SaveStocktakeCountsInput? LastStocktakeCounts { get; private set; }

        public InventoryResult<Guid> ManualAdjustmentResult { get; set; } = InventoryResult<Guid>.Success(Guid.NewGuid());
        public InventoryResult<Guid> OpeningBalanceResult { get; set; } = InventoryResult<Guid>.Success(Guid.NewGuid());
        public InventoryResult SaveStocktakeResult { get; set; } = InventoryResult.Success();
        public InventoryResult PostStocktakeResult { get; set; } = InventoryResult.Success();

        public Task<InventoryResult<WarehouseOptionResult?>> GetDefaultWarehouseAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(InventoryResult<WarehouseOptionResult?>.Success(null));

        public Task<InventoryResult<PagedResult<VariantStockResult>>> SearchBalancesAsync(StockBalanceSearchCriteria criteria, CancellationToken cancellationToken = default)
            => Task.FromResult(InventoryResult<PagedResult<VariantStockResult>>.Success(new([], 1, 25, 0)));

        public Task<InventoryResult<ProductStockResult>> GetProductStockAsync(Guid productId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult<VariantStockResult>> GetVariantStockAsync(Guid variantId, CancellationToken cancellationToken = default, Guid? warehouseId = null)
            => Task.FromResult(InventoryResult<VariantStockResult>.NotFound("VariantNotFound"));

        public Task<InventoryResult<PagedResult<StockMovementResult>>> SearchMovementsAsync(StockMovementSearchCriteria criteria, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>> ListOpeningBalanceBatchesAsync(int pageNumber = 1, int pageSize = InventoryDefaults.DefaultPageSize, CancellationToken cancellationToken = default, Guid? warehouseId = null)
            => throw new NotImplementedException();

        public Task<InventoryResult<OpeningBalanceBatchDetailResult>> GetOpeningBalanceBatchAsync(Guid batchId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult<PagedResult<StocktakeSessionSummaryResult>>> ListStocktakeSessionsAsync(StocktakeStatus? status = null, int pageNumber = 1, int pageSize = InventoryDefaults.DefaultPageSize, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult<StocktakeSessionDetailResult>> GetStocktakeSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult<Guid>> PostManualAdjustmentAsync(ManualAdjustmentInput input, string performedByUserId, CancellationToken cancellationToken = default)
        {
            LastManualAdjustment = input;
            return Task.FromResult(ManualAdjustmentResult);
        }

        public Task<InventoryResult<Guid>> PostOpeningBalanceBatchAsync(CreateOpeningBalanceBatchInput input, string performedByUserId, CancellationToken cancellationToken = default)
        {
            LastOpeningBalance = input;
            return Task.FromResult(OpeningBalanceResult);
        }

        public Task<InventoryResult<Guid>> CreateStocktakeDraftAsync(CreateStocktakeInput input, string startedByUserId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult> SaveStocktakeCountsAsync(SaveStocktakeCountsInput input, CancellationToken cancellationToken = default)
        {
            LastStocktakeCounts = input;
            return Task.FromResult(SaveStocktakeResult);
        }

        public Task<InventoryResult> RefreshStocktakeSnapshotsAsync(Guid sessionId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult> PostStocktakeAsync(Guid sessionId, string postedByUserId, CancellationToken cancellationToken = default)
            => Task.FromResult(PostStocktakeResult);

        public Task<InventoryResult> CancelStocktakeAsync(Guid sessionId, string cancelledByUserId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult<IReadOnlyList<WarehouseSummaryResult>>> ListWarehousesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(InventoryResult<IReadOnlyList<WarehouseSummaryResult>>.Success([]));

        public Task<InventoryResult<WarehouseSummaryResult>> GetWarehouseAsync(Guid warehouseId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>> ListWarehouseResponsibleUserOptionsAsync(string? includeUserId = null, CancellationToken cancellationToken = default)
            => Task.FromResult(InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>.Success([]));

        public Task<InventoryResult<Guid>> CreateWarehouseAsync(CreateWarehouseInput input, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult> UpdateWarehouseAsync(UpdateWarehouseInput input, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult> SetWarehouseActiveAsync(Guid warehouseId, bool isActive, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult> SetDefaultWarehouseAsync(Guid warehouseId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult<PagedResult<StockTransferSummaryResult>>> ListStockTransfersAsync(StockTransferStatus? status = null, Guid? warehouseId = null, int pageNumber = 1, int pageSize = InventoryDefaults.DefaultPageSize, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult<StockTransferDetailResult>> GetStockTransferAsync(Guid transferId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult<Guid>> CreateStockTransferAsync(CreateStockTransferInput input, string performedByUserId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult> PostStockTransferAsync(Guid transferId, string postedByUserId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<InventoryResult> CancelStockTransferAsync(Guid transferId, string cancelledByUserId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();
    }

    private sealed class FakeCatalogUseCases : ICatalogUseCases
    {
        public Task<CatalogResult<Guid>> CreateProductAsync(CreateProductInput input, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult<CatalogProductResult>> GetProductAsync(Guid productId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult> UpdateProductAsync(UpdateProductInput input, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult> ActivateProductAsync(Guid productId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult> DeactivateProductAsync(Guid productId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult<Guid>> AddVariantAsync(Guid productId, CreateVariantInput input, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult<CatalogVariantDetailResult>> GetVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult> UpdateVariantAsync(UpdateVariantInput input, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult> ActivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult> DeactivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult<Guid>> CreateCategoryAsync(string name, Guid? parentCategoryId = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult> UpdateCategoryNameAsync(Guid categoryId, string name, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult> DeleteCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult<IReadOnlyList<CatalogCategoryResult>>> ListCategoriesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CatalogResult<IReadOnlyList<CatalogCategoryResult>>.Success([]));

        public Task<CatalogResult<Guid>> CreateBrandAsync(string name, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult> UpdateBrandNameAsync(Guid brandId, string name, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult> DeleteBrandAsync(Guid brandId, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<CatalogResult<IReadOnlyList<CatalogBrandResult>>> ListBrandsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CatalogResult<IReadOnlyList<CatalogBrandResult>>.Success([]));

        public Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken = default)
            => Task.FromResult(CatalogResult<IReadOnlyList<CatalogProductResult>>.Success([]));

        public Task<CatalogResult<Guid>> CreateUnitOfMeasureAsync(CreateUnitOfMeasureInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> UpdateUnitOfMeasureAsync(UpdateUnitOfMeasureInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<UnitOfMeasureResult>> GetUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeleteUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> ActivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeactivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<IReadOnlyList<UnitOfMeasureResult>>> ListUnitsOfMeasureAsync(bool includeInactive = false, CancellationToken cancellationToken = default) => Task.FromResult(CatalogResult<IReadOnlyList<UnitOfMeasureResult>>.Success([]));
        public Task<CatalogResult<Guid>> AddVariantUnitAsync(CreateProductVariantUnitInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> UpdateVariantUnitAsync(UpdateProductVariantUnitInput input, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> ActivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeactivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult> DeleteVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsAsync(Guid productVariantId, bool includeInactive = false, CancellationToken cancellationToken = default) => Task.FromResult(CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success([]));
    }
}
