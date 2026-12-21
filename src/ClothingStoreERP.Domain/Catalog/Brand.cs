namespace ClothingStoreERP.Domain.Catalog;

public sealed class Brand
{
    private readonly List<Product> _products = [];

    private Brand()
    {
        Name = null!;
    }

    private Brand(string name)
    {
        Id = Guid.NewGuid();
        Name = name.Trim();
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAtUtc { get; private set; }

    public IReadOnlyCollection<Product> Products => _products.AsReadOnly();

    public static Brand Create(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new Brand(name);
    }

    public void UpdateName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
    }

    public void SoftDelete(DateTimeOffset deletedAtUtc)
    {
        if (IsDeleted)
        {
            return;
        }

        IsDeleted = true;
        DeletedAtUtc = deletedAtUtc;
    }

    public string GetNameComparisonKey()
    {
        return Name.ToUpperInvariant();
    }

    internal void AddProduct(Product product)
    {
        _products.Add(product);
    }

    internal void RemoveProduct(Product product)
    {
        _products.Remove(product);
    }
}
