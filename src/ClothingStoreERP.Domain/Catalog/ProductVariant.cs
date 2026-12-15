namespace ClothingStoreERP.Domain.Catalog;

public sealed class ProductVariant
{
    private ProductVariant()
    {
        Sku = null!;
    }

    private ProductVariant(Guid id, string sku, decimal sellingPrice, string? barcode, string? size, string? color)
    {
        Id = id;
        Sku = sku;
        SellingPrice = sellingPrice;
        Barcode = barcode;
        Size = size;
        Color = color;
        IsActive = true;
    }

    public Guid Id { get; private set; }

    public Product? Product { get; private set; }

    public string Sku { get; private set; }

    public decimal SellingPrice { get; private set; }

    public string? Barcode { get; private set; }

    public string? Size { get; private set; }

    public string? Color { get; private set; }

    public bool IsActive { get; private set; }

    public static ProductVariant Create(
        string sku,
        decimal sellingPrice,
        string? barcode = null,
        string? size = null,
        string? color = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sku);
        ValidateSellingPrice(sellingPrice);

        var normalizedBarcode = NormalizeOptionalBarcode(barcode);
        var trimmedSku = sku.Trim();

        return new ProductVariant(Guid.NewGuid(), trimmedSku, sellingPrice, normalizedBarcode, size, color);
    }

    public void ChangeSellingPrice(decimal sellingPrice)
    {
        ValidateSellingPrice(sellingPrice);
        SellingPrice = sellingPrice;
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
        return barcode;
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
}
