namespace ClothingStoreERP.Domain.Catalog;

public sealed class ProductVariant
{
    public const int ImagePathMaxLength = Product.ImagePathMaxLength;

    private ProductVariant()
    {
        Sku = null!;
    }

    private ProductVariant(
        Guid id,
        string sku,
        decimal sellingPrice,
        string? barcode,
        string? size,
        string? color,
        decimal? defaultPurchasePrice,
        string? imagePath)
    {
        Id = id;
        Sku = sku;
        SellingPrice = sellingPrice;
        Barcode = barcode;
        Size = size;
        Color = color;
        DefaultPurchasePrice = defaultPurchasePrice;
        ImagePath = imagePath;
        IsActive = true;
    }

    public Guid Id { get; private set; }

    public Product? Product { get; private set; }

    public string Sku { get; private set; }

    public decimal SellingPrice { get; private set; }

    /// <summary>
    /// Optional reference purchase price used strictly to pre-fill new purchase invoice lines.
    /// Does not participate in MWAC inventory costing, valuation, or accounting.
    /// </summary>
    public decimal? DefaultPurchasePrice { get; private set; }

    public string? Barcode { get; private set; }

    public string? Size { get; private set; }

    public string? Color { get; private set; }

    public string? ImagePath { get; private set; }

    public bool IsActive { get; private set; }

    public static ProductVariant Create(
        string sku,
        decimal sellingPrice,
        string? barcode = null,
        string? size = null,
        string? color = null,
        decimal? defaultPurchasePrice = null,
        string? imagePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sku);
        ValidateSellingPrice(sellingPrice);
        ValidateOptionalPurchasePrice(defaultPurchasePrice);

        var normalizedBarcode = NormalizeOptionalBarcode(barcode);
        var normalizedImagePath = NormalizeOptionalImagePath(imagePath);
        var trimmedSku = sku.Trim();

        return new ProductVariant(
            Guid.NewGuid(),
            trimmedSku,
            sellingPrice,
            normalizedBarcode,
            size,
            color,
            defaultPurchasePrice,
            normalizedImagePath);
    }

    public void ChangeSellingPrice(decimal sellingPrice)
    {
        ValidateSellingPrice(sellingPrice);
        SellingPrice = sellingPrice;
    }

    public void ChangeDefaultPurchasePrice(decimal? defaultPurchasePrice)
    {
        ValidateOptionalPurchasePrice(defaultPurchasePrice);
        DefaultPurchasePrice = defaultPurchasePrice;
    }

    public void SetImage(string? imagePath)
    {
        ImagePath = NormalizeOptionalImagePath(imagePath);
    }

    public void UpdateFixedFields(string? size, string? color)
    {
        Size = size;
        Color = color;
    }

    public void ReplaceBarcode(string? barcode)
    {
        Barcode = NormalizeOptionalBarcode(barcode);
    }

    public void RemoveBarcode()
    {
        Barcode = null;
    }

    public void Activate()
    {
        IsActive = true;
    }

    public void Deactivate()
    {
        IsActive = false;
    }

    public string GetSkuComparisonKey()
    {
        return Sku.ToUpperInvariant();
    }

    internal void AttachTo(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);

        if (Product is not null)
        {
            throw new InvalidOperationException("A Variant can belong to only one Product.");
        }

        Product = product;
    }

    internal void ChangeSku(string sku)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sku);
        Sku = sku.Trim();
    }

    private static string? NormalizeOptionalBarcode(string? barcode)
    {
        if (barcode is null)
        {
            return null;
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(barcode);
        return barcode.Trim();
    }

    private static string? NormalizeOptionalImagePath(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return null;
        }

        var trimmed = imagePath.Trim();
        if (trimmed.Length > ImagePathMaxLength)
        {
            throw new ArgumentException($"Image path cannot exceed {ImagePathMaxLength} characters.", nameof(imagePath));
        }

        return trimmed;
    }

    private static void ValidateSellingPrice(decimal sellingPrice)
    {
        if (sellingPrice < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sellingPrice), "Selling Price cannot be negative.");
        }

        var scale = (decimal.GetBits(sellingPrice)[3] >> 16) & 0xff;
        if (scale > 2)
        {
            throw new ArgumentException("Selling Price supports at most two decimal places.", nameof(sellingPrice));
        }
    }

    private static void ValidateOptionalPurchasePrice(decimal? defaultPurchasePrice)
    {
        if (!defaultPurchasePrice.HasValue)
        {
            return;
        }

        if (defaultPurchasePrice.Value < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(defaultPurchasePrice), "Default Purchase Price cannot be negative.");
        }

        var scale = (decimal.GetBits(defaultPurchasePrice.Value)[3] >> 16) & 0xff;
        if (scale > 2)
        {
            throw new ArgumentException("Default Purchase Price supports at most two decimal places.", nameof(defaultPurchasePrice));
        }
    }
}
