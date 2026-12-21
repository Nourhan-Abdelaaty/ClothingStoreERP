using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Web.Models;

namespace ClothingStoreERP.UnitTests.Sales;

public sealed class SalesViewModelTests
{
    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();
        var context = new ValidationContext(model);
        Validator.TryValidateObject(model, context, results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void CustomerFormViewModelValidatesNameEmailAndCreditLimit()
    {
        var invalid = new CustomerFormViewModel { Name = "", CreditLimit = -10m, Email = "not-an-email" };
        var errors = Validate(invalid);
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(CustomerFormViewModel.Name)));
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(CustomerFormViewModel.CreditLimit)));
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(CustomerFormViewModel.Email)));

        var valid = new CustomerFormViewModel { Name = "Ahmed Ali", CreditLimit = 0m, Email = "ahmed@example.com" };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void SalesInvoiceLineFormItemValidatesPositiveQuantityAndNonNegativeDiscount()
    {
        var invalid = new SalesInvoiceLineFormItem
        {
            ProductVariantId = Guid.NewGuid(),
            Quantity = 0m,
            LineDiscountValue = -1m
        };
        var errors = Validate(invalid);
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(SalesInvoiceLineFormItem.Quantity)));
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(SalesInvoiceLineFormItem.LineDiscountValue)));

        var valid = new SalesInvoiceLineFormItem
        {
            ProductVariantId = Guid.NewGuid(),
            Quantity = 1.5m,
            LineDiscountValue = 0m
        };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void SalesPaymentMethodLineFormItemRequiresPositiveAmount()
    {
        var invalid = new SalesPaymentMethodLineFormItem
        {
            PaymentMethod = SalesPaymentMethod.Cash,
            Amount = 0m
        };
        Assert.NotEmpty(Validate(invalid));

        var valid = new SalesPaymentMethodLineFormItem
        {
            PaymentMethod = SalesPaymentMethod.Cash,
            Amount = 100.50m
        };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void PosViewModelDefaultsToWalkInCashSale()
    {
        var vm = new PosViewModel();
        Assert.Null(vm.CustomerId);
        Assert.Equal(SaleType.Cash, vm.SaleType);
        Assert.Empty(vm.Lines);
        Assert.Empty(vm.Payments);
    }

    [Fact]
    public void VoidSalesPaymentViewModelRequiresReasonAndRespectsMaxLength()
    {
        var missingReason = new VoidSalesPaymentViewModel
        {
            PaymentId = Guid.NewGuid(),
            Reason = ""
        };
        var missingErrors = Validate(missingReason);
        Assert.Contains(missingErrors, e => e.MemberNames.Contains(nameof(VoidSalesPaymentViewModel.Reason)));

        var tooLongReason = new VoidSalesPaymentViewModel
        {
            PaymentId = Guid.NewGuid(),
            Reason = new string('x', SalesPayment.VoidReasonMaxLength + 1)
        };
        var lengthErrors = Validate(tooLongReason);
        Assert.Contains(lengthErrors, e => e.MemberNames.Contains(nameof(VoidSalesPaymentViewModel.Reason)));

        var valid = new VoidSalesPaymentViewModel
        {
            PaymentId = Guid.NewGuid(),
            Reason = "Entered duplicate cash payment"
        };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void CreateSalesPaymentViewModelRequiresInvoiceAndDefaultsCashLine()
    {
        var invalid = new CreateSalesPaymentViewModel { SalesInvoiceId = null };
        var errors = Validate(invalid);
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(CreateSalesPaymentViewModel.SalesInvoiceId)));

        var line = Assert.Single(invalid.MethodLines);
        Assert.Equal(SalesPaymentMethod.Cash, line.PaymentMethod);

        var valid = new CreateSalesPaymentViewModel { SalesInvoiceId = Guid.NewGuid() };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void SalesPaymentSearchViewModelDefaultsPagination()
    {
        var vm = new SalesPaymentSearchViewModel();
        Assert.Equal(1, vm.PageNumber);
        Assert.True(vm.PageSize > 0);
        Assert.Empty(vm.Customers);
        Assert.Null(vm.Results);
    }

    [Fact]
    public void CreateSalesReturnViewModelValidatesRequiredFieldsAndSettlementAmounts()
    {
        var invalid = new CreateSalesReturnViewModel
        {
            SalesInvoiceId = null,
            Reason = "",
            CashRefundAmount = -1m,
            CustomerCreditAmount = -2m,
            BalanceReductionAmount = -3m
        };
        var errors = Validate(invalid);
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(CreateSalesReturnViewModel.SalesInvoiceId)));
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(CreateSalesReturnViewModel.Reason)));
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(CreateSalesReturnViewModel.CashRefundAmount)));
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(CreateSalesReturnViewModel.CustomerCreditAmount)));
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(CreateSalesReturnViewModel.BalanceReductionAmount)));

        var tooLongReason = new CreateSalesReturnViewModel
        {
            SalesInvoiceId = Guid.NewGuid(),
            Reason = new string('r', SalesReturn.ReasonMaxLength + 1)
        };
        Assert.Contains(Validate(tooLongReason), e => e.MemberNames.Contains(nameof(CreateSalesReturnViewModel.Reason)));

        var valid = new CreateSalesReturnViewModel
        {
            SalesInvoiceId = Guid.NewGuid(),
            Reason = "Size exchange requested by customer",
            ReturnType = SalesReturnType.Exchange
        };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void SalesReturnLineFormItemRejectsNegativeQuantity()
    {
        var invalid = new SalesReturnLineFormItem
        {
            SalesInvoiceLineId = Guid.NewGuid(),
            Quantity = -0.5m
        };
        Assert.Contains(Validate(invalid), e => e.MemberNames.Contains(nameof(SalesReturnLineFormItem.Quantity)));

        var valid = new SalesReturnLineFormItem
        {
            SalesInvoiceLineId = Guid.NewGuid(),
            Quantity = 0m
        };
        Assert.Empty(Validate(valid));
    }

    [Fact]
    public void SalesReturnSearchViewModelDefaultsPagination()
    {
        var vm = new SalesReturnSearchViewModel();
        Assert.Equal(1, vm.PageNumber);
        Assert.True(vm.PageSize > 0);
        Assert.Empty(vm.Customers);
        Assert.Null(vm.Results);
    }

    [Fact]
    public void SalesInvoiceFormAndPosViewModelsDefaultVariantPickerOptions()
    {
        var invoiceVm = new SalesInvoiceFormViewModel();
        Assert.Empty(invoiceVm.VariantOptions);
        Assert.False(invoiceVm.VariantPickerUsesLiveSearch);

        var posVm = new PosViewModel();
        Assert.Empty(posVm.VariantOptions);
        Assert.False(posVm.VariantPickerUsesLiveSearch);

        var option = new SalesVariantOptionViewModel(
            Guid.NewGuid(),
            "Cotton Shirt",
            "SHIRT-L-BLK",
            "6221234567890",
            "L",
            "Black",
            250.00m,
            12.000m);
        Assert.Equal("Cotton Shirt", option.ProductName);
        Assert.Equal(250.00m, option.SellingPrice);
        Assert.Equal(12.000m, option.QuantityOnHand);
    }

    [Fact]
    public void ApproveSalesInvoiceViewModelSupportsSplitPaymentMethodsAndValidatesReferenceLength()
    {
        var vm = new ApproveSalesInvoiceViewModel
        {
            Id = Guid.NewGuid(),
            PaymentNotes = "Partial payment at approval",
            InitialPayments =
            [
                new SalesInitialPaymentFormItem { PaymentMethod = SalesPaymentMethod.Cash, Amount = 100m },
                new SalesInitialPaymentFormItem { PaymentMethod = SalesPaymentMethod.BankTransfer, Amount = 200m, ReferenceNumber = "BNK-12345" },
                new SalesInitialPaymentFormItem { PaymentMethod = SalesPaymentMethod.VodafoneCash, Amount = 150m, ReferenceNumber = "VF-98765" }
            ]
        };

        Assert.Empty(Validate(vm));
        Assert.All(vm.InitialPayments, p => Assert.Empty(Validate(p)));

        var zeroInitial = new SalesInitialPaymentFormItem { PaymentMethod = SalesPaymentMethod.Cash, Amount = 0m };
        Assert.Empty(Validate(zeroInitial));

        var tooLongRef = new SalesInitialPaymentFormItem
        {
            PaymentMethod = SalesPaymentMethod.BankTransfer,
            Amount = 50m,
            ReferenceNumber = new string('R', SalesPaymentMethodLine.ReferenceNumberMaxLength + 1)
        };
        Assert.Contains(Validate(tooLongRef), e => e.MemberNames.Contains(nameof(SalesInitialPaymentFormItem.ReferenceNumber)));

        var negativeAmt = new SalesInitialPaymentFormItem
        {
            PaymentMethod = SalesPaymentMethod.VodafoneCash,
            Amount = -10m
        };
        Assert.Contains(Validate(negativeAmt), e => e.MemberNames.Contains(nameof(SalesInitialPaymentFormItem.Amount)));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("ar-EG")]
    public void DecimalRangeValidationWorksUnderEnglishAndArabicCultures(string cultureName)
    {
        var originalCulture = System.Globalization.CultureInfo.CurrentCulture;
        var originalUiCulture = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            var culture = new System.Globalization.CultureInfo(cultureName);
            System.Globalization.CultureInfo.CurrentCulture = culture;
            System.Globalization.CultureInfo.CurrentUICulture = culture;

            Assert.Empty(Validate(new SalesInvoiceLineFormItem { ProductVariantId = Guid.NewGuid(), Quantity = 0.001m }));
            Assert.Empty(Validate(new SalesInvoiceLineFormItem { ProductVariantId = Guid.NewGuid(), Quantity = 1.250m }));
            Assert.Empty(Validate(new SalesInvoiceLineFormItem { ProductVariantId = Guid.NewGuid(), Quantity = 12.500m }));
            Assert.NotEmpty(Validate(new SalesInvoiceLineFormItem { ProductVariantId = Guid.NewGuid(), Quantity = 0m }));

            Assert.Empty(Validate(new SalesPaymentMethodLineFormItem { PaymentMethod = SalesPaymentMethod.Cash, Amount = 0.01m }));
            Assert.Empty(Validate(new SalesPaymentMethodLineFormItem { PaymentMethod = SalesPaymentMethod.BankTransfer, Amount = 5000.00m }));
            Assert.Empty(Validate(new SalesInitialPaymentFormItem { PaymentMethod = SalesPaymentMethod.VodafoneCash, Amount = 0m }));
            Assert.NotEmpty(Validate(new SalesInitialPaymentFormItem { PaymentMethod = SalesPaymentMethod.Cash, Amount = -1m }));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = originalCulture;
            System.Globalization.CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    [Fact]
    public void SalesInvoiceFormViewModelDefaultsOneEditableInitialPaymentRow()
    {
        var vm = new SalesInvoiceFormViewModel();
        var pay = Assert.Single(vm.InitialPayments);
        Assert.Equal(SalesPaymentMethod.Cash, pay.PaymentMethod);
        Assert.Equal(0m, pay.Amount);
    }
}
