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

    public const string CategoryNameUniqueIndex = "IX_Categories_NormalizedName";
    public const string BrandNameUniqueIndex = "IX_Brands_NormalizedName";
    public const string VariantSkuUniqueIndex = "IX_ProductVariants_NormalizedSku";
    public const string VariantBarcodeUniqueIndex = "IX_ProductVariants_Barcode";
    public const string SellingPriceNonNegativeCheckConstraint = "CK_ProductVariants_SellingPrice_NonNegative";
}
