using System.Globalization;
using ClothingStoreERP.Web.Localization;
using ClothingStoreERP.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.Extensions.Primitives;

namespace ClothingStoreERP.UnitTests.Localization;

public sealed class InvariantDecimalModelBinderTests
{
    private sealed class SimpleValueProvider(string key, string value) : IValueProvider
    {
        public bool ContainsPrefix(string prefix) => string.Equals(prefix, key, StringComparison.OrdinalIgnoreCase);

        public ValueProviderResult GetValue(string requestedKey) =>
            string.Equals(requestedKey, key, StringComparison.OrdinalIgnoreCase)
                ? new ValueProviderResult(new StringValues(value), CultureInfo.CurrentCulture)
                : ValueProviderResult.None;
    }

    private static async Task<DefaultModelBindingContext> BindAsync<TModel>(
        string propertyName,
        string rawValue,
        string cultureName)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            var metadataProvider = new EmptyModelMetadataProvider();
            var metadata = metadataProvider.GetMetadataForProperty(typeof(TModel), propertyName);
            var context = new DefaultModelBindingContext
            {
                ActionContext = new Microsoft.AspNetCore.Mvc.ActionContext
                {
                    HttpContext = new DefaultHttpContext()
                },
                ModelMetadata = metadata,
                ModelName = propertyName,
                ModelState = new ModelStateDictionary(),
                ValueProvider = new SimpleValueProvider(propertyName, rawValue)
            };

            var binder = new InvariantDecimalModelBinder();
            await binder.BindModelAsync(context);
            return context;
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    [Theory]
    [InlineData("ar-EG", "100.00", 100.00)]
    [InlineData("ar-EG", "100.50", 100.50)]
    [InlineData("ar-EG", "0.01", 0.01)]
    [InlineData("en-US", "100.00", 100.00)]
    [InlineData("en-US", "100.50", 100.50)]
    [InlineData("en-US", "0.01", 0.01)]
    public async Task UnitPriceBindsDotDecimalsUnderArabicAndEnglishCultures(
        string cultureName,
        string rawValue,
        decimal expected)
    {
        var context = await BindAsync<SalesInvoiceLineFormItem>(nameof(SalesInvoiceLineFormItem.UnitPrice), rawValue, cultureName);

        Assert.True(context.Result.IsModelSet);
        Assert.Equal(0, context.ModelState.ErrorCount);
        Assert.Equal(expected, Assert.IsType<decimal>(context.Result.Model));
    }

    [Theory]
    [InlineData("ar-EG", "0.001", 0.001)]
    [InlineData("ar-EG", "1.250", 1.250)]
    [InlineData("ar-EG", "12.500", 12.500)]
    [InlineData("en-US", "0.001", 0.001)]
    [InlineData("en-US", "1.250", 1.250)]
    [InlineData("en-US", "12.500", 12.500)]
    public async Task QuantityPreservesThreeDecimalPrecisionUnderArabicAndEnglishCultures(
        string cultureName,
        string rawValue,
        decimal expected)
    {
        var context = await BindAsync<SalesInvoiceLineFormItem>(nameof(SalesInvoiceLineFormItem.Quantity), rawValue, cultureName);

        Assert.True(context.Result.IsModelSet);
        Assert.Equal(0, context.ModelState.ErrorCount);
        var bound = Assert.IsType<decimal>(context.Result.Model);
        Assert.Equal(expected, bound);
    }

    [Theory]
    [InlineData("ar-EG", "0.01", 0.01)]
    [InlineData("ar-EG", "2000.00", 2000.00)]
    [InlineData("en-US", "0.01", 0.01)]
    [InlineData("en-US", "2000.00", 2000.00)]
    public async Task PaymentAmountBindsUnderArabicAndEnglishCultures(
        string cultureName,
        string rawValue,
        decimal expected)
    {
        var context = await BindAsync<SalesPaymentMethodLineFormItem>(nameof(SalesPaymentMethodLineFormItem.Amount), rawValue, cultureName);

        Assert.True(context.Result.IsModelSet);
        Assert.Equal(0, context.ModelState.ErrorCount);
        Assert.Equal(expected, Assert.IsType<decimal>(context.Result.Model));
    }

    [Theory]
    [InlineData("ar-EG", "abc")]
    [InlineData("ar-EG", "12.34.56")]
    [InlineData("en-US", "abc")]
    [InlineData("en-US", "12.34.56")]
    public async Task InvalidDecimalIsRejectedAndNeverReplacedWithZero(string cultureName, string rawValue)
    {
        var context = await BindAsync<SalesInvoiceLineFormItem>(nameof(SalesInvoiceLineFormItem.UnitPrice), rawValue, cultureName);

        Assert.False(context.Result.IsModelSet);
        Assert.False(context.ModelState.IsValid);
        Assert.True(context.ModelState.ContainsKey(nameof(SalesInvoiceLineFormItem.UnitPrice)));
    }
}
