using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.UnitTests.Catalog;

public sealed class UnitsOfMeasureTests
{
    [Fact]
    public void UnitOfMeasure_CreateAndNormalize_Succeeds()
    {
        var unit = UnitOfMeasure.Create("  Carton  ", "  ctn ", allowFractions: false);

        Assert.Equal("Carton", unit.Name);
        Assert.Equal("ctn", unit.Symbol);
        Assert.False(unit.AllowFractions);
        Assert.True(unit.IsActive);
        Assert.Equal("CARTON", unit.GetNameComparisonKey());
    }

    [Fact]
    public void ProductVariantUnit_BaseUnitMustHaveFactorOne()
    {
        Assert.Throws<ArgumentException>(() => ProductVariantUnit.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            conversionFactor: 12m,
            sellingPrice: 100m,
            isBaseUnit: true));
    }

    [Fact]
    public void ProductVariantUnit_BaseUnitCannotBeDeactivated()
    {
        var unit = ProductVariantUnit.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            conversionFactor: 1m,
            sellingPrice: 10m,
            isBaseUnit: true);

        Assert.Throws<InvalidOperationException>(() => unit.Deactivate());
    }

    [Fact]
    public void QuantityValidation_FractionPolicyAndBaseQuantity_WorkAsExpected()
    {
        Assert.Throws<ArgumentException>(() =>
            QuantityValidation.EnsureValidFractionPolicy(1.5m, allowFractions: false, "qty"));

        QuantityValidation.EnsureValidFractionPolicy(1.5m, allowFractions: true, "qty");
        Assert.Equal(24m, QuantityValidation.ComputeBaseQuantity(2m, 12m));
        Assert.Equal(0.750m, QuantityValidation.ComputeBaseQuantity(0.75m, 1m));
    }

    [Fact]
    public void SalesAndPurchaseLines_ComputeBaseQuantitiesFromConversionFactor()
    {
        var unitId = Guid.NewGuid();
        var salesLine = SalesInvoiceLine.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-1",
            "Milk",
            quantity: 2m,
            unitPrice: 100m,
            unitOfMeasureId: unitId,
            unitNameSnapshot: "Carton",
            conversionFactorSnapshot: 12m);

        Assert.Equal(unitId, salesLine.UnitOfMeasureId);
        Assert.Equal("Carton", salesLine.UnitNameSnapshot);
        Assert.Equal(12m, salesLine.ConversionFactorSnapshot);
        Assert.Equal(24m, salesLine.BaseQuantity);

        var purchaseLine = PurchaseInvoiceLine.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-1",
            quantity: 3m,
            acceptedQuantity: 2m,
            rejectedQuantity: 1m,
            unitPurchasePrice: 80m,
            rejectionReason: "Damaged",
            unitOfMeasureId: unitId,
            unitNameSnapshot: "Carton",
            conversionFactorSnapshot: 12m);

        Assert.Equal(36m, purchaseLine.BaseQuantity);
        Assert.Equal(24m, purchaseLine.BaseAcceptedQuantity);
    }

    [Fact]
    public void ReturnLines_DefaultToFactorOne_AndSupportExplicitSnapshot()
    {
        var defaultSalesReturn = SalesReturnLine.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-1",
            quantity: 2m,
            netDiscountedReturnAmount: 50m);

        Assert.Equal(1m, defaultSalesReturn.ConversionFactorSnapshot);
        Assert.Equal(2m, defaultSalesReturn.BaseQuantity);

        var unitId = Guid.NewGuid();
        var purchaseReturn = PurchaseReturnLine.CreateWithDiscount(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-1",
            returnQuantity: 2m,
            originalInvoiceLineUnitPurchasePrice: 80m,
            proratedDiscountAmount: 0m,
            unitOfMeasureId: unitId,
            unitNameSnapshot: "Carton",
            conversionFactorSnapshot: 12m);

        Assert.Equal(24m, purchaseReturn.BaseQuantity);
        Assert.Equal("Carton", purchaseReturn.UnitNameSnapshot);
    }
}
