using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Web.Models;

namespace ClothingStoreERP.UnitTests.Inventory;

public sealed class InventoryViewModelTests
{
    [Fact]
    public void SearchViewModelsDefaultToPageSize25()
    {
        Assert.Equal(25, new StockBalanceSearchViewModel().PageSize);
        Assert.Equal(25, new StockMovementSearchViewModel().PageSize);
        Assert.Equal(25, new OpeningBalanceBatchListViewModel().PageSize);
        Assert.Equal(25, new StocktakeListViewModel().PageSize);
    }

    [Fact]
    public void ManualAdjustmentRequiresVariantQuantityAndReason()
    {
        var model = new ManualAdjustmentViewModel();
        var results = Validate(model);

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.ProductVariantId)));
        Assert.Contains(results, r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.Quantity)));
        Assert.Contains(results, r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.Reason)));
    }

    [Fact]
    public void ManualAdjustmentRejectsNonPositiveAndExcessScaleQuantities()
    {
        var zero = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Direction = StockMovementDirection.Increase,
            Quantity = 0m,
            TotalValue = 100m,
            Reason = "Recount"
        };
        Assert.Contains(Validate(zero), r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.Quantity)));

        var tooManyDecimals = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Direction = StockMovementDirection.Increase,
            Quantity = 1.2345m,
            TotalValue = 100m,
            Reason = "Recount"
        };
        Assert.Contains(Validate(tooManyDecimals), r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.Quantity)));

        var valid = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Direction = StockMovementDirection.Decrease,
            Quantity = 2.375m,
            Reason = "Damaged item",
            Notes = "Box torn"
        };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void ManualAdjustmentRejectsOverlongReasonAndNotes()
    {
        var model = new ManualAdjustmentViewModel
        {
            ProductVariantId = Guid.NewGuid(),
            Quantity = 1m,
            Reason = new string('R', 201),
            Notes = new string('N', 1001)
        };
        var results = Validate(model);

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.Reason)));
        Assert.Contains(results, r => r.MemberNames.Contains(nameof(ManualAdjustmentViewModel.Notes)));
    }

    [Fact]
    public void CreateOpeningBalanceRejectsEmptyAndDuplicateVariantLines()
    {
        var empty = new CreateOpeningBalanceViewModel { Lines = [] };
        Assert.Contains(Validate(empty), r => r.MemberNames.Contains(nameof(CreateOpeningBalanceViewModel.Lines)));

        var variantId = Guid.NewGuid();
        var duplicate = new CreateOpeningBalanceViewModel
        {
            Lines =
            [
                new() { ProductVariantId = variantId, Quantity = 5m, TotalValue = 500m },
                new() { ProductVariantId = variantId, Quantity = 3m, TotalValue = 300m }
            ]
        };
        Assert.NotEmpty(Validate(duplicate));

        var valid = new CreateOpeningBalanceViewModel
        {
            Lines =
            [
                new() { ProductVariantId = Guid.NewGuid(), Quantity = 1.500m, TotalValue = 150.00m },
                new() { ProductVariantId = Guid.NewGuid(), Quantity = 2.250m, TotalValue = 225.50m }
            ]
        };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void CreateStocktakeSubsetRequiresAtLeastOneSelection()
    {
        var emptySubset = new CreateStocktakeViewModel { ScopeType = StocktakeScopeType.Subset };
        Assert.Contains(Validate(emptySubset), r => r.MemberNames.Contains(nameof(CreateStocktakeViewModel.ScopeType)));

        var explicitId = Guid.NewGuid();
        var validSubset = new CreateStocktakeViewModel
        {
            ScopeType = StocktakeScopeType.Subset,
            ExplicitVariantIdsText = explicitId.ToString()
        };
        Assert.Empty(Validate(validSubset));
        Assert.Contains(explicitId, validSubset.GetCombinedVariantIds());

        var allActive = new CreateStocktakeViewModel { ScopeType = StocktakeScopeType.AllActive };
        Assert.Empty(Validate(allActive));
    }

    [Fact]
    public void StocktakeCountLineAllowsNullAndZeroButRejectsNegativeOrExcessScale()
    {
        Assert.Empty(Validate(new StocktakeCountLineViewModel { ProductVariantId = Guid.NewGuid(), PhysicalQuantity = null }));
        Assert.Empty(Validate(new StocktakeCountLineViewModel { ProductVariantId = Guid.NewGuid(), PhysicalQuantity = 0m }));
        Assert.Empty(Validate(new StocktakeCountLineViewModel { ProductVariantId = Guid.NewGuid(), PhysicalQuantity = 10.125m }));

        var negative = Validate(new StocktakeCountLineViewModel { ProductVariantId = Guid.NewGuid(), PhysicalQuantity = -0.001m });
        Assert.Contains(negative, r => r.MemberNames.Contains(nameof(StocktakeCountLineViewModel.PhysicalQuantity)));

        var excessScale = Validate(new StocktakeCountLineViewModel { ProductVariantId = Guid.NewGuid(), PhysicalQuantity = 1.2345m });
        Assert.Contains(excessScale, r => r.MemberNames.Contains(nameof(StocktakeCountLineViewModel.PhysicalQuantity)));
    }

    [Fact]
    public void InventoryDecimalViewsEmitExpectedInvariantMarkersAndJsReindexesValues()
    {
        var repoRoot = FindRepoRoot();
        var webRoot = Path.Combine(repoRoot, "src", "ClothingStoreERP.Web");

        var openingBalanceView = File.ReadAllText(Path.Combine(webRoot, "Views", "Inventory", "CreateOpeningBalance.cshtml"));
        Assert.Contains("name=\"Lines[@i].Quantity\" type=\"number\" step=\"0.001\"", openingBalanceView);
        Assert.Contains("<input type=\"hidden\" name=\"__Invariant\" value=\"Lines[@i].Quantity\" />", openingBalanceView);
        Assert.Contains("name=\"Lines[__index__].Quantity\" type=\"number\" step=\"0.001\"", openingBalanceView);
        Assert.Contains("<input type=\"hidden\" name=\"__Invariant\" value=\"Lines[__index__].Quantity\" />", openingBalanceView);

        var stocktakeView = File.ReadAllText(Path.Combine(webRoot, "Views", "Inventory", "StocktakeDetails.cshtml"));
        Assert.Contains("name=\"Lines[@i].PhysicalQuantity\"", stocktakeView);
        Assert.Contains("step=\"0.001\"", stocktakeView);
        Assert.Contains("<input type=\"hidden\" name=\"__Invariant\" value=\"Lines[@i].PhysicalQuantity\" />", stocktakeView);

        // Adjust uses asp-for="Quantity" which emits __Invariant automatically — verify no manual duplicate exists.
        var adjustView = File.ReadAllText(Path.Combine(webRoot, "Views", "Inventory", "Adjust.cshtml"));
        Assert.Contains("asp-for=\"Quantity\" type=\"number\" step=\"0.001\"", adjustView);
        Assert.DoesNotContain("name=\"__Invariant\"", adjustView);

        var inventoryJs = File.ReadAllText(Path.Combine(webRoot, "wwwroot", "js", "inventory.js"));
        Assert.Contains("input[type=\"hidden\"][name=\"__Invariant\"]", inventoryJs);
        Assert.Contains("el.setAttribute(\"value\", value.replace(/Lines\\[[^\\]]+\\]/g, `Lines[${index}]`));", inventoryJs);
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

    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();
        var context = new ValidationContext(model);
        Validator.TryValidateObject(model, context, results, validateAllProperties: true);
        return results;
    }
}
