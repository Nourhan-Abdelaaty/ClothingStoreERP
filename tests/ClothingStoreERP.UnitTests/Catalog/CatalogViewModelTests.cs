using System.ComponentModel.DataAnnotations;
using System.Globalization;
using ClothingStoreERP.Web.Models;

namespace ClothingStoreERP.UnitTests.Catalog;

public sealed class CatalogViewModelTests
{
    [Fact]
    public void CreateProductRequiresNameCategoryInitialPriceAndBaseUnit()
    {
        var model = new CreateProductViewModel();
        var results = Validate(model);

        Assert.Contains(results, result => result.MemberNames.Contains(nameof(CreateProductViewModel.Name)));
        Assert.Contains(results, result => result.MemberNames.Contains(nameof(CreateProductViewModel.CategoryId)));
        Assert.Contains(results, result => result.MemberNames.Contains(nameof(CreateProductViewModel.InitialSellingPrice)));
        Assert.Contains(results, result => result.MemberNames.Contains(nameof(CreateProductViewModel.InitialBaseUnitId)));
    }

    [Fact]
    public void CreateProductRejectsOverlongFields()
    {
        var model = new CreateProductViewModel
        {
            Name = new string('N', 201),
            CategoryId = Guid.NewGuid(),
            InitialSku = new string('S', 201),
            InitialSellingPrice = 10m,
            InitialBarcode = new string('B', 201),
            InitialSize = new string('Z', 101),
            InitialColor = new string('C', 101)
        };
        var results = Validate(model);

        Assert.Contains(results, result => result.MemberNames.Contains(nameof(CreateProductViewModel.Name)));
        Assert.Contains(results, result => result.MemberNames.Contains(nameof(CreateProductViewModel.InitialSku)));
        Assert.Contains(results, result => result.MemberNames.Contains(nameof(CreateProductViewModel.InitialBarcode)));
        Assert.Contains(results, result => result.MemberNames.Contains(nameof(CreateProductViewModel.InitialSize)));
        Assert.Contains(results, result => result.MemberNames.Contains(nameof(CreateProductViewModel.InitialColor)));
    }

    [Fact]
    public void CreateProductAcceptsZeroPriceAndBlankOptionalSku()
    {
        var model = new CreateProductViewModel
        {
            Name = "Simple Product",
            CategoryId = Guid.NewGuid(),
            InitialSellingPrice = 0m,
            InitialBaseUnitId = Guid.NewGuid(),
            InitialSku = null,
            InitialBarcode = null,
            InitialSize = null,
            InitialColor = null
        };

        Assert.Empty(Validate(model));
    }

    [Fact]
    public void InitialAdditionalVariantAndAddVariantRequireBaseUnit()
    {
        var additionalMissing = Validate(new InitialVariantInputViewModel { SellingPrice = 50m });
        Assert.Contains(additionalMissing, result => result.MemberNames.Contains(nameof(InitialVariantInputViewModel.BaseUnitId)));

        var additionalValid = Validate(new InitialVariantInputViewModel { SellingPrice = 50m, BaseUnitId = Guid.NewGuid() });
        Assert.Empty(additionalValid);

        var addVariantMissing = Validate(new AddVariantViewModel { ProductId = Guid.NewGuid(), SellingPrice = 75m });
        Assert.Contains(addVariantMissing, result => result.MemberNames.Contains(nameof(AddVariantViewModel.BaseUnitId)));

        var addVariantValid = Validate(new AddVariantViewModel { ProductId = Guid.NewGuid(), SellingPrice = 75m, BaseUnitId = Guid.NewGuid() });
        Assert.Empty(addVariantValid);
    }

    [Fact]
    public void EditVariantRequiresPriceAndAcceptableLengths()
    {
        var missing = new EditVariantViewModel();
        var missingResults = Validate(missing);
        Assert.Contains(missingResults, result => result.MemberNames.Contains(nameof(EditVariantViewModel.SellingPrice)));

        var valid = new EditVariantViewModel
        {
            ProductId = Guid.NewGuid(),
            VariantId = Guid.NewGuid(),
            Sku = "SKU-1",
            SellingPrice = 149.95m,
            Size = "M",
            Color = "Blue"
        };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void CategoryAndBrandCreationFormsRequireNames()
    {
        var categoryResults = Validate(new CategoryListViewModel());
        var brandResults = Validate(new BrandListViewModel());

        Assert.Contains(categoryResults, result => result.MemberNames.Contains(nameof(CategoryListViewModel.NewCategoryName)));
        Assert.Contains(brandResults, result => result.MemberNames.Contains(nameof(BrandListViewModel.NewBrandName)));
    }

    [Fact]
    public void EditCategoryRequiresName()
    {
        var results = Validate(new EditCategoryViewModel { CategoryId = Guid.NewGuid(), Name = string.Empty });
        Assert.Contains(results, result => result.MemberNames.Contains(nameof(EditCategoryViewModel.Name)));

        var valid = Validate(new EditCategoryViewModel { CategoryId = Guid.NewGuid(), Name = "Outerwear" });
        Assert.Empty(valid);
    }

    [Fact]
    public void EditBrandRequiresNameAndRejectsOverlongValue()
    {
        var missing = Validate(new EditBrandViewModel { BrandId = Guid.NewGuid(), Name = string.Empty });
        Assert.Contains(missing, result => result.MemberNames.Contains(nameof(EditBrandViewModel.Name)));

        var overlong = Validate(new EditBrandViewModel { BrandId = Guid.NewGuid(), Name = new string('B', 201) });
        Assert.Contains(overlong, result => result.MemberNames.Contains(nameof(EditBrandViewModel.Name)));

        var valid = Validate(new EditBrandViewModel { BrandId = Guid.NewGuid(), Name = "Example  Brand" });
        Assert.Empty(valid);
    }

    [Fact]
    public void UnitCreateAndEditFormsRequireNameAndRejectOverlongFields()
    {
        var createMissing = Validate(new UnitOfMeasureListViewModel());
        Assert.Contains(createMissing, result => result.MemberNames.Contains(nameof(UnitOfMeasureListViewModel.NewName)));

        var createOverlong = Validate(new UnitOfMeasureListViewModel
        {
            NewName = new string('U', 101),
            NewSymbol = new string('S', 21)
        });
        Assert.Contains(createOverlong, result => result.MemberNames.Contains(nameof(UnitOfMeasureListViewModel.NewName)));
        Assert.Contains(createOverlong, result => result.MemberNames.Contains(nameof(UnitOfMeasureListViewModel.NewSymbol)));

        var editMissing = Validate(new EditUnitOfMeasureViewModel { UnitOfMeasureId = Guid.NewGuid(), Name = string.Empty });
        Assert.Contains(editMissing, result => result.MemberNames.Contains(nameof(EditUnitOfMeasureViewModel.Name)));

        var editOverlong = Validate(new EditUnitOfMeasureViewModel
        {
            UnitOfMeasureId = Guid.NewGuid(),
            Name = new string('U', 101),
            Symbol = new string('S', 21)
        });
        Assert.Contains(editOverlong, result => result.MemberNames.Contains(nameof(EditUnitOfMeasureViewModel.Name)));
        Assert.Contains(editOverlong, result => result.MemberNames.Contains(nameof(EditUnitOfMeasureViewModel.Symbol)));

        var editValid = Validate(new EditUnitOfMeasureViewModel
        {
            UnitOfMeasureId = Guid.NewGuid(),
            Name = "Piece",
            Symbol = "pcs",
            AllowFractions = false
        });
        Assert.Empty(editValid);
    }

    [Fact]
    public void UnitNameRequiredMessageIsLocalizedInArabicAndEnglish()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUICulture = CultureInfo.CurrentUICulture;

        try
        {
            var arabic = CultureInfo.GetCultureInfo("ar-EG");
            CultureInfo.CurrentCulture = arabic;
            CultureInfo.CurrentUICulture = arabic;
            var arabicError = Assert.Single(
                Validate(new UnitOfMeasureListViewModel()),
                result => result.MemberNames.Contains(nameof(UnitOfMeasureListViewModel.NewName)));
            Assert.Equal("اسم الوحدة مطلوب.", arabicError.ErrorMessage);

            var english = CultureInfo.GetCultureInfo("en-US");
            CultureInfo.CurrentCulture = english;
            CultureInfo.CurrentUICulture = english;
            var englishError = Assert.Single(
                Validate(new EditUnitOfMeasureViewModel()),
                result => result.MemberNames.Contains(nameof(EditUnitOfMeasureViewModel.Name)));
            Assert.Equal("Unit name is required.", englishError.ErrorMessage);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUICulture;
        }
    }

    [Fact]
    public void CategoryHierarchyOrdersParentsBeforeChildrenWithDepthAndCounts()
    {
        var rootId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var grandChildId = Guid.NewGuid();
        var model = new CategoryListViewModel
        {
            Categories =
            [
                new(grandChildId, "Polo Shirts", childId, "Shirts"),
                new(childId, "Shirts", rootId, "Clothing"),
                new(rootId, "Clothing", null, null)
            ]
        };

        var hierarchy = model.BuildHierarchy();

        Assert.Equal(3, hierarchy.Count);
        Assert.Equal(rootId, hierarchy[0].Category.Id);
        Assert.Equal(0, hierarchy[0].Depth);
        Assert.Equal(1, hierarchy[0].ChildCount);
        Assert.Equal(childId, hierarchy[1].Category.Id);
        Assert.Equal(1, hierarchy[1].Depth);
        Assert.Equal(1, hierarchy[1].ChildCount);
        Assert.Equal(grandChildId, hierarchy[2].Category.Id);
        Assert.Equal(2, hierarchy[2].Depth);
        Assert.Equal(0, hierarchy[2].ChildCount);
    }

    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();
        var context = new ValidationContext(model);
        Validator.TryValidateObject(model, context, results, validateAllProperties: true);
        return results;
    }
}
