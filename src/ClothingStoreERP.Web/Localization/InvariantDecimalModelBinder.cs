using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ClothingStoreERP.Web.Localization;

public sealed class InvariantDecimalModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var underlyingType = Nullable.GetUnderlyingType(context.Metadata.ModelType) ?? context.Metadata.ModelType;
        return underlyingType == typeof(decimal) ? new InvariantDecimalModelBinder() : null;
    }
}

/// <summary>
/// Parses decimal form values using InvariantCulture (dot decimal separator emitted by HTML numeric inputs
/// and dir="ltr" hidden fields) across both en-US and ar-EG request cultures, falling back to CurrentCulture
/// when a localized decimal separator is provided. Never silently replaces invalid values with zero.
/// </summary>
public sealed class InvariantDecimalModelBinder : IModelBinder
{
    private const NumberStyles AllowedStyles =
        NumberStyles.AllowLeadingSign
        | NumberStyles.AllowDecimalPoint
        | NumberStyles.AllowLeadingWhite
        | NumberStyles.AllowTrailingWhite;

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var modelName = bindingContext.ModelName;
        var valueProviderResult = bindingContext.ValueProvider.GetValue(modelName);
        if (valueProviderResult == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(modelName, valueProviderResult);
        var rawValue = valueProviderResult.FirstValue;

        if (string.IsNullOrWhiteSpace(rawValue))
        {
            if (bindingContext.ModelMetadata.IsReferenceOrNullableType)
            {
                bindingContext.Result = ModelBindingResult.Success(null);
                return Task.CompletedTask;
            }

            bindingContext.ModelState.TryAddModelError(
                modelName,
                bindingContext.ModelMetadata.ModelBindingMessageProvider.ValueMustNotBeNullAccessor(rawValue ?? string.Empty));
            return Task.CompletedTask;
        }

        if (decimal.TryParse(rawValue, AllowedStyles, CultureInfo.InvariantCulture, out var invariantValue))
        {
            bindingContext.Result = ModelBindingResult.Success(invariantValue);
            return Task.CompletedTask;
        }

        if (!CultureInfo.CurrentCulture.Equals(CultureInfo.InvariantCulture)
            && decimal.TryParse(rawValue, AllowedStyles, CultureInfo.CurrentCulture, out var localizedValue))
        {
            bindingContext.Result = ModelBindingResult.Success(localizedValue);
            return Task.CompletedTask;
        }

        bindingContext.ModelState.TryAddModelError(
            modelName,
            bindingContext.ModelMetadata.ModelBindingMessageProvider.AttemptedValueIsInvalidAccessor(
                rawValue,
                bindingContext.ModelMetadata.DisplayName ?? bindingContext.ModelMetadata.Name ?? modelName));

        return Task.CompletedTask;
    }
}
