using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Web.Models;

namespace ClothingStoreERP.UnitTests.Purchasing;

public sealed class PurchasingViewModelTests
{
    private static List<ValidationResult> Validate(object model)
    {
        var context = new ValidationContext(model);
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, context, results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void SupplierFormViewModel_RequiresNameAndValidatesOptionalEmailAndLengths()
    {
        var missingName = new SupplierFormViewModel { Name = "" };
        Assert.Contains(Validate(missingName), r => r.MemberNames.Contains(nameof(SupplierFormViewModel.Name)));

        var badEmail = new SupplierFormViewModel { Name = "Al Nour", Email = "not-an-email" };
        Assert.Contains(Validate(badEmail), r => r.MemberNames.Contains(nameof(SupplierFormViewModel.Email)));

        var valid = new SupplierFormViewModel
        {
            Name = "Al Nour Textiles",
            Phone = "01012345678",
            Email = "sales@alnour.example",
            Address = "Cairo",
            Notes = "Cotton supplier"
        };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void RecordPaymentFormViewModel_RequiresPositiveAmount()
    {
        var zero = new RecordPaymentFormViewModel
        {
            PurchaseInvoiceId = Guid.NewGuid(),
            Amount = 0m,
            PaymentMethod = PaymentMethod.Cash
        };
        Assert.Contains(Validate(zero), r => r.MemberNames.Contains(nameof(RecordPaymentFormViewModel.Amount)));

        var valid = new RecordPaymentFormViewModel
        {
            PurchaseInvoiceId = Guid.NewGuid(),
            Amount = 150.50m,
            PaymentMethod = PaymentMethod.VodafoneCash,
            ReferenceNumber = "VF-123"
        };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void VoidPaymentFormViewModel_RequiresReason()
    {
        var missing = new VoidPaymentFormViewModel { PaymentId = Guid.NewGuid(), Reason = "   " };
        Assert.Contains(Validate(missing), r => r.MemberNames.Contains(nameof(VoidPaymentFormViewModel.Reason)));

        var valid = new VoidPaymentFormViewModel { PaymentId = Guid.NewGuid(), Reason = "Duplicate entry" };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void PurchaseReturnFormViewModel_RequiresReason()
    {
        var missing = new PurchaseReturnFormViewModel { PurchaseInvoiceId = Guid.NewGuid(), Reason = "" };
        Assert.Contains(Validate(missing), r => r.MemberNames.Contains(nameof(PurchaseReturnFormViewModel.Reason)));

        var valid = new PurchaseReturnFormViewModel { PurchaseInvoiceId = Guid.NewGuid(), Reason = "Damaged goods" };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void PurchaseInvoiceFormViewModel_AllowsOptionalSupplierInvoiceNumber()
    {
        var model = new PurchaseInvoiceFormViewModel
        {
            SupplierId = Guid.NewGuid(),
            SupplierInvoiceNumber = null,
            InvoiceDate = new DateOnly(2026, 12, 20),
            DiscountType = DiscountType.None,
            DiscountValue = 0m
        };
        Assert.Empty(Validate(model));
    }

    [Fact]
    public void PurchaseInvoiceFormViewModel_DefaultsInitialPaymentMethodToCash()
    {
        var model = new PurchaseInvoiceFormViewModel();
        Assert.Equal(PaymentMethod.Cash, model.InitialPaymentMethod);
    }
}
