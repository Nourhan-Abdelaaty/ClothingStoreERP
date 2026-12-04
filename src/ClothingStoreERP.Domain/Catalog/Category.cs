namespace ClothingStoreERP.Domain.Catalog;

public sealed class Category
{
    private readonly List<Category> _children = [];
    private readonly List<Product> _products = [];

    private Category(string name, Category? parent)
    {
        Id = Guid.NewGuid();
        Name = name.Trim();
        Parent = parent;
        parent?._children.Add(this);
    }

    public Guid Id { get; }

    public string Name { get; }

    public Category? Parent { get; }

    public IReadOnlyCollection<Category> Children => _children.AsReadOnly();

    public IReadOnlyCollection<Product> Products => _products.AsReadOnly();

    public static Category Create(string name, Category? parent = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new Category(name, parent);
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
