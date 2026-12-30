namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;

internal static class CatalogModelConstants
{
    public const string NormalizedNameColumn = "NormalizedName";
    public const string NormalizedSkuColumn = "NormalizedSku";
    public const string NormalizedComparisonCollation = "Latin1_General_100_BIN2";
    public const string ParentCategoryIdColumn = "ParentCategoryId";
    public const string CategoryIdColumn = "CategoryId";
    public const string CategoryIdProperty = "CategoryFk";
    public const string BrandIdColumn = "BrandId";
    public const string BrandIdProperty = "BrandFk";
    public const string ProductIdColumn = "ProductId";

    public const string CategoryNameUniqueIndex = "IX_Categories_ParentCategoryId_NormalizedName";
    public const string BrandNameUniqueIndex = "IX_Brands_NormalizedName";
    public const string VariantSkuUniqueIndex = "IX_ProductVariants_NormalizedSku";
    public const string VariantBarcodeUniqueIndex = "IX_ProductVariants_Barcode";
    public const string SellingPriceNonNegativeCheckConstraint = "CK_ProductVariants_SellingPrice_NonNegative";
    public const string DefaultPurchasePriceNonNegativeCheckConstraint = "CK_ProductVariants_DefaultPurchasePrice_NonNegative";

    public const string UnitsOfMeasureTable = "UnitsOfMeasure";
    public const string UnitOfMeasureNameUniqueIndex = "IX_UnitsOfMeasure_NormalizedName";

    public const string ProductVariantUnitsTable = "ProductVariantUnits";
    public const string ProductVariantUnitUniqueIndex = "IX_ProductVariantUnits_ProductVariantId_UnitOfMeasureId";
    public const string ProductVariantUnitBarcodeUniqueIndex = "IX_ProductVariantUnits_Barcode";
    public const string ProductVariantUnitConversionFactorCheckConstraint = "CK_ProductVariantUnits_ConversionFactor_Positive";
    public const string ProductVariantUnitSellingPriceCheckConstraint = "CK_ProductVariantUnits_SellingPrice_NonNegative";
    public const string ProductVariantUnitBaseFactorCheckConstraint = "CK_ProductVariantUnits_BaseUnit_FactorOne";
}
