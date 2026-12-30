namespace ClothingStoreERP.Domain.Catalog;

public sealed class Product
{
    public const int ImagePathMaxLength = 500;

    private readonly List<ProductVariant> _variants = [];
    private readonly HashSet<string> _retainedSkuKeys = new(StringComparer.OrdinalIgnoreCase);

    private Product()
    {
        Name = null!;
        Category = null!;
    }

    private Product(
        Guid id,
        string name,
        string? description,
        Category category,
        Brand? brand,
        IEnumerable<ProductVariant> initialVariants,
        string? imagePath)
    {
        Id = id;
        Name = name;
        Description = description;
        Category = category;
        Brand = brand;
        ImagePath = NormalizeOptionalImagePath(imagePath);
        IsActive = true;

        foreach (var variant in initialVariants)
        {
            AddVariant(variant);
        }

        Category.AddProduct(this);
        Brand?.AddProduct(this);
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public string? ImagePath { get; private set; }

    public Category Category { get; private set; }

    public Guid CategoryId => Category.Id;

    public Brand? Brand { get; private set; }

    public Guid? BrandId => Brand?.Id;

    public bool IsActive { get; private set; }

    public IReadOnlyCollection<ProductVariant> Variants => _variants.AsReadOnly();

    public static Product Create(
        string name,
        Category category,
        IEnumerable<ProductVariant> initialVariants,
        string? description = null,
        Brand? brand = null,
        string? imagePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(initialVariants);

        var variants = initialVariants.ToList();
        if (variants.Count == 0)
        {
            throw new ArgumentException("A Product requires at least one initial Variant.", nameof(initialVariants));
        }

        var initialSkuKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var variant in variants)
        {
            ArgumentNullException.ThrowIfNull(variant);

            if (variant.Product is not null)
            {
                throw new InvalidOperationException("A Variant can belong to only one Product.");
            }

            if (!initialSkuKeys.Add(variant.GetSkuComparisonKey()))
            {
                throw new InvalidOperationException("A retained or previously used SKU cannot be reused within this Product.");
            }
        }

        return new Product(Guid.NewGuid(), name.Trim(), description, category, brand, variants, imagePath);
    }

    public void SetImage(string? imagePath)
    {
        ImagePath = NormalizeOptionalImagePath(imagePath);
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

    public void UpdateDetails(string name, Category category, string? description = null, Brand? brand = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(category);

        if (!ReferenceEquals(Category, category))
        {
            Category.RemoveProduct(this);
            category.AddProduct(this);
            Category = category;
        }

        if (!ReferenceEquals(Brand, brand))
        {
            Brand?.RemoveProduct(this);
            brand?.AddProduct(this);
            Brand = brand;
        }

        Name = name.Trim();
        Description = description;
    }

    public void AddVariant(ProductVariant variant)
    {
        ArgumentNullException.ThrowIfNull(variant);

        var skuKey = variant.GetSkuComparisonKey();
        if (_retainedSkuKeys.Contains(skuKey)
            || _variants.Any(existing => existing.GetSkuComparisonKey() == skuKey))
        {
            throw new InvalidOperationException("A retained or previously used SKU cannot be reused within this Product.");
        }

        variant.AttachTo(this);
        _variants.Add(variant);
        _retainedSkuKeys.Add(skuKey);
    }

    public void ChangeVariantSku(Guid variantId, string newSku)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newSku);

        var variant = _variants.SingleOrDefault(candidate => candidate.Id == variantId)
            ?? throw new InvalidOperationException("The Variant does not belong to this Product.");

        var trimmedSku = newSku.Trim();
        var skuKey = trimmedSku.ToUpperInvariant();

        if (_retainedSkuKeys.Contains(skuKey)
            && !variant.Sku.Equals(trimmedSku, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("A retained or previously used SKU cannot be reused within this Product.");
        }

        foreach (var candidate in _variants)
        {
            if (!candidate.Id.Equals(variant.Id)
                && candidate.Sku.Equals(trimmedSku, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("A retained or previously used SKU cannot be reused within this Product.");
            }
        }

        variant.ChangeSku(trimmedSku);
        _retainedSkuKeys.Add(skuKey);
    }

    public void Activate()
    {
        IsActive = true;
    }

    public void Deactivate()
    {
        IsActive = false;
    }
}
