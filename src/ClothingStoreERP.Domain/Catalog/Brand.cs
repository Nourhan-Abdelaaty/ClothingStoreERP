namespace ClothingStoreERP.Domain.Catalog;

public sealed class Brand
{
    private readonly List<Product> _products = [];

    private Brand(string name)
    {
        Id = Guid.NewGuid();
        Name = name.Trim();
    }

    public Guid Id { get; }

    public string Name { get; }

    public IReadOnlyCollection<Product> Products => _products.AsReadOnly();

    public static Brand Create(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new Brand(name);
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
