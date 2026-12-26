using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Sales;

public sealed class SalesInvoiceLine
{
    public const int SkuSnapshotMaxLength = 200;
    public const int ProductNameSnapshotMaxLength = 200;
    public const int UnitNameSnapshotMaxLength = 100;

    private SalesInvoiceLine()
    {
        SkuSnapshot = null!;
        ProductNameSnapshot = null!;
    }

    private SalesInvoiceLine(
        Guid id,
        Guid salesInvoiceId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        string productNameSnapshot,
        decimal quantity,
        decimal unitPrice,
        decimal grossLineTotal,
        DiscountType lineDiscountType,
        decimal lineDiscountValue,
        decimal lineDiscountAmount,
        decimal netLineTotal,
        Guid? unitOfMeasureId,
        string? unitNameSnapshot,
        decimal conversionFactorSnapshot,
        decimal baseQuantity)
    {
        Id = id;
        SalesInvoiceId = salesInvoiceId;
        ProductId = productId;
        ProductVariantId = productVariantId;
        SkuSnapshot = skuSnapshot;
        ProductNameSnapshot = productNameSnapshot;
        Quantity = quantity;
        UnitPrice = unitPrice;
        GrossLineTotal = grossLineTotal;
        LineDiscountType = lineDiscountType;
        LineDiscountValue = lineDiscountValue;
        LineDiscountAmount = lineDiscountAmount;
        NetLineTotal = netLineTotal;
        UnitOfMeasureId = unitOfMeasureId;
        UnitNameSnapshot = unitNameSnapshot;
        ConversionFactorSnapshot = conversionFactorSnapshot;
        BaseQuantity = baseQuantity;
    }

    public Guid Id { get; private set; }

    public Guid SalesInvoiceId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid ProductVariantId { get; private set; }

    public string SkuSnapshot { get; private set; }

    public string ProductNameSnapshot { get; private set; }

    public decimal Quantity { get; private set; }

    public Guid? UnitOfMeasureId { get; private set; }

    public string? UnitNameSnapshot { get; private set; }

    public decimal ConversionFactorSnapshot { get; private set; } = 1m;

    public decimal BaseQuantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal GrossLineTotal { get; private set; }

    /// <summary>
    /// Line-level discount type (UD-03): None, FixedAmount, or Percentage.
    /// </summary>
    public DiscountType LineDiscountType { get; private set; }

    public decimal LineDiscountValue { get; private set; }

    public decimal LineDiscountAmount { get; private set; }

    public decimal NetLineTotal { get; private set; }

    /// <summary>
    /// Captured MWAC Cost of Goods Sold for this line at invoice approval (Phase 7).
    /// Null only for historical pre-Phase-7 rows.
    /// </summary>
    public decimal? CogsAmount { get; private set; }

    public void RecordCogsAmount(decimal cogsAmount)
    {
        MoneyValidation.EnsureNonNegative(cogsAmount, nameof(cogsAmount));
        if (CogsAmount.HasValue)
        {
            throw new InvalidOperationException("COGS amount has already been recorded for this sales invoice line.");
        }

        CogsAmount = MoneyValidation.Round2(cogsAmount);
    }

    public static SalesInvoiceLine Create(
        Guid salesInvoiceId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        string productNameSnapshot,
        decimal quantity,
        decimal unitPrice,
        DiscountType lineDiscountType = DiscountType.None,
        decimal lineDiscountValue = 0m,
        Guid? unitOfMeasureId = null,
        string? unitNameSnapshot = null,
        decimal conversionFactorSnapshot = 1m)
    {
        if (salesInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Sales Invoice ID cannot be empty.", nameof(salesInvoiceId));
        }

        if (productId == Guid.Empty)
        {
            throw new ArgumentException("Product ID cannot be empty.", nameof(productId));
        }

        if (productVariantId == Guid.Empty)
        {
            throw new ArgumentException("Product Variant ID cannot be empty.", nameof(productVariantId));
        }

        var trimmedSku = NormalizeRequired(skuSnapshot, SkuSnapshotMaxLength, nameof(skuSnapshot));
        var trimmedProductName = NormalizeRequired(productNameSnapshot, ProductNameSnapshotMaxLength, nameof(productNameSnapshot));

        QuantityValidation.EnsurePositive(quantity, nameof(quantity));
        MoneyValidation.EnsureNonNegative(unitPrice, nameof(unitPrice));

        if (!Enum.IsDefined(lineDiscountType))
        {
            throw new ArgumentOutOfRangeException(nameof(lineDiscountType), "Invalid line discount type.");
        }

        var grossLineTotal = MoneyValidation.Round2(quantity * unitPrice);
        if (grossLineTotal > MoneyValidation.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "Line total exceeds the maximum supported decimal(18,2) value.");
        }

        decimal normalizedDiscountValue;
        decimal discountAmount;

        switch (lineDiscountType)
        {
            case DiscountType.None:
                normalizedDiscountValue = 0m;
                discountAmount = 0m;
                break;

            case DiscountType.FixedAmount:
                MoneyValidation.EnsureNonNegative(lineDiscountValue, nameof(lineDiscountValue));
                if (lineDiscountValue > grossLineTotal)
                {
                    throw new ArgumentOutOfRangeException(nameof(lineDiscountValue), "Line fixed discount cannot exceed gross line total.");
                }

                normalizedDiscountValue = lineDiscountValue;
                discountAmount = lineDiscountValue;
                break;

            case DiscountType.Percentage:
                MoneyValidation.EnsureNonNegative(lineDiscountValue, nameof(lineDiscountValue));
                if (lineDiscountValue > 100m)
                {
                    throw new ArgumentOutOfRangeException(nameof(lineDiscountValue), "Line percentage discount must be between 0 and 100.");
                }

                normalizedDiscountValue = lineDiscountValue;
                discountAmount = MoneyValidation.Round2(grossLineTotal * lineDiscountValue / 100m);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(lineDiscountType), "Invalid line discount type.");
        }

        var netLineTotal = grossLineTotal - discountAmount;
        if (netLineTotal < 0m)
        {
            throw new InvalidOperationException("Line net total cannot be negative.");
        }

        var baseQuantity = QuantityValidation.ComputeBaseQuantity(quantity, conversionFactorSnapshot, nameof(quantity));
        var normalizedUnitName = string.IsNullOrWhiteSpace(unitNameSnapshot)
            ? null
            : NormalizeRequired(unitNameSnapshot, UnitNameSnapshotMaxLength, nameof(unitNameSnapshot));

        return new SalesInvoiceLine(
            Guid.NewGuid(),
            salesInvoiceId,
            productId,
            productVariantId,
            trimmedSku,
            trimmedProductName,
            quantity,
            unitPrice,
            grossLineTotal,
            lineDiscountType,
            normalizedDiscountValue,
            discountAmount,
            netLineTotal,
            unitOfMeasureId,
            normalizedUnitName,
            conversionFactorSnapshot,
            baseQuantity);
    }

    private static string NormalizeRequired(string value, int maxLength, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"Value cannot exceed {maxLength} characters.", paramName);
        }

        return trimmed;
    }
}
