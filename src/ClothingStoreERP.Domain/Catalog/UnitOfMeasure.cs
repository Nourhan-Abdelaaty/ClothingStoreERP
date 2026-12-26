namespace ClothingStoreERP.Domain.Catalog;

public sealed class UnitOfMeasure
{
    public const int NameMaxLength = 100;
    public const int SymbolMaxLength = 20;

    private UnitOfMeasure()
    {
        Name = null!;
    }

    private UnitOfMeasure(Guid id, string name, string? symbol, bool allowFractions, bool isActive)
    {
        Id = id;
        Name = name;
        Symbol = symbol;
        AllowFractions = allowFractions;
        IsActive = isActive;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public string? Symbol { get; private set; }

    public bool AllowFractions { get; private set; }

    public bool IsActive { get; private set; }

    public static UnitOfMeasure Create(string name, string? symbol = null, bool allowFractions = false)
    {
        var trimmedName = NormalizeRequiredName(name);
        var normalizedSymbol = NormalizeOptionalSymbol(symbol);
        return new UnitOfMeasure(Guid.NewGuid(), trimmedName, normalizedSymbol, allowFractions, isActive: true);
    }

    public void Update(string name, string? symbol, bool allowFractions)
    {
        Name = NormalizeRequiredName(name);
        Symbol = NormalizeOptionalSymbol(symbol);
        AllowFractions = allowFractions;
    }

    public void Activate()
    {
        IsActive = true;
    }

    public void Deactivate()
    {
        IsActive = false;
    }

    public string GetNameComparisonKey()
    {
        return Name.Trim().ToUpperInvariant();
    }

    private static string NormalizeRequiredName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        if (trimmed.Length > NameMaxLength)
        {
            throw new ArgumentException($"Unit name cannot exceed {NameMaxLength} characters.", nameof(name));
        }

        return trimmed;
    }

    private static string? NormalizeOptionalSymbol(string? symbol)
    {
        if (string.IsNullOrWhiteSpace(symbol))
        {
            return null;
        }

        var trimmed = symbol.Trim();
        if (trimmed.Length > SymbolMaxLength)
        {
            throw new ArgumentException($"Unit symbol cannot exceed {SymbolMaxLength} characters.", nameof(symbol));
        }

        return trimmed;
    }
}
