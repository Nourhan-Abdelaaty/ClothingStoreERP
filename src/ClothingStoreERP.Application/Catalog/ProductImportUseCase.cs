using System.Globalization;
using System.Text;

namespace ClothingStoreERP.Application.Catalog;

public sealed class ProductImportUseCase : IProductImportUseCase
{
    private const int ProductNameMaxLength = 200;
    private const int BarcodeMaxLength = 200;
    private const int SizeMaxLength = 100;
    private const int ColorMaxLength = 100;

    private readonly ICatalogUseCases _catalog;

    public ProductImportUseCase(ICatalogUseCases catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        _catalog = catalog;
    }

    public async Task<ProductImportReport> ImportAsync(
        IReadOnlyList<ProductImportRawRow> rows,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);

        if (rows.Count == 0)
        {
            return new ProductImportReport(0, 0, 0, 0, [], UpdatedProductsCount: 0);
        }

        var categoriesResult = await _catalog.ListCategoriesAsync(cancellationToken);
        var brandsResult = await _catalog.ListBrandsAsync(cancellationToken);
        var unitsResult = await _catalog.ListUnitsOfMeasureAsync(includeInactive: true, cancellationToken);

        if (categoriesResult.Outcome != CatalogOutcome.Succeeded
            || brandsResult.Outcome != CatalogOutcome.Succeeded
            || unitsResult.Outcome != CatalogOutcome.Succeeded)
        {
            var failureRows = rows
                .Select(r => BuildFailedRow(r, [new ProductImportErrorDetail("LoadLookupsFailed")]))
                .ToList();
            return new ProductImportReport(rows.Count, 0, failureRows.Count, 0, failureRows, UpdatedProductsCount: 0);
        }

        var categories = CategoryHierarchy.WithPathsAndHierarchy(categoriesResult.Value ?? []);
        var categoryByPath = new Dictionary<string, CatalogCategoryResult>(StringComparer.OrdinalIgnoreCase);
        var categoriesByName = new Dictionary<string, List<CatalogCategoryResult>>(StringComparer.OrdinalIgnoreCase);

        foreach (var cat in categories)
        {
            var pathKey = NormalizePathKey(cat.DisplayPath);
            categoryByPath.TryAdd(pathKey, cat);

            var nameKey = cat.Name.Trim();
            if (!categoriesByName.TryGetValue(nameKey, out var list))
            {
                list = [];
                categoriesByName[nameKey] = list;
            }
            list.Add(cat);
        }

        var brandByName = new Dictionary<string, CatalogBrandResult>(StringComparer.OrdinalIgnoreCase);
        foreach (var brand in brandsResult.Value ?? [])
        {
            brandByName.TryAdd(brand.Name.Trim(), brand);
        }

        var unitByName = new Dictionary<string, UnitOfMeasureResult>(StringComparer.OrdinalIgnoreCase);
        var unitBySymbol = new Dictionary<string, UnitOfMeasureResult>(StringComparer.OrdinalIgnoreCase);
        foreach (var unit in unitsResult.Value ?? [])
        {
            unitByName.TryAdd(unit.Name.Trim(), unit);
            if (!string.IsNullOrWhiteSpace(unit.Symbol))
            {
                unitBySymbol.TryAdd(unit.Symbol.Trim(), unit);
            }
        }

        var resultsByRowNumber = new Dictionary<int, ProductImportRowResult>(rows.Count);
        var seenBarcodes = new Dictionary<string, int>(StringComparer.Ordinal);
        var existingProductCache = new Dictionary<string, CatalogProductMatchResult?>(StringComparer.OrdinalIgnoreCase);
        var fileGroupsByName = new Dictionary<string, (int FirstRowNumber, Guid CategoryId, Guid? BrandId)>(StringComparer.OrdinalIgnoreCase);

        var newProductGroups = new Dictionary<string, List<ValidatedRow>>(StringComparer.OrdinalIgnoreCase);
        var newProductGroupOrder = new List<string>();

        var existingProductGroups = new Dictionary<Guid, List<ValidatedRow>>();
        var existingProductOrder = new List<Guid>();

        foreach (var raw in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var errors = new List<ProductImportErrorDetail>();

            var productName = raw.ProductName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(productName))
            {
                errors.Add(new ProductImportErrorDetail("ProductNameRequired"));
            }
            else if (productName.Length > ProductNameMaxLength)
            {
                errors.Add(new ProductImportErrorDetail("ProductNameTooLong"));
            }

            var description = NormalizeOptional(raw.Description);

            Guid? categoryId = null;
            var rawCategory = raw.Category?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(rawCategory))
            {
                errors.Add(new ProductImportErrorDetail("CategoryRequired"));
            }
            else
            {
                var normalizedPath = NormalizePathKey(rawCategory);
                if (categoryByPath.TryGetValue(normalizedPath, out var pathMatch))
                {
                    categoryId = pathMatch.Id;
                }
                else if (categoriesByName.TryGetValue(rawCategory, out var nameMatches))
                {
                    if (nameMatches.Count == 1)
                    {
                        categoryId = nameMatches[0].Id;
                    }
                    else
                    {
                        errors.Add(new ProductImportErrorDetail("CategoryAmbiguous", rawCategory));
                    }
                }
                else
                {
                    errors.Add(new ProductImportErrorDetail("CategoryNotFound", rawCategory));
                }
            }

            Guid? brandId = null;
            var rawBrand = NormalizeOptional(raw.Brand);
            if (rawBrand is not null)
            {
                if (brandByName.TryGetValue(rawBrand, out var brandMatch))
                {
                    brandId = brandMatch.Id;
                }
                else
                {
                    errors.Add(new ProductImportErrorDetail("BrandNotFound", rawBrand));
                }
            }

            Guid? baseUnitId = null;
            var rawUnit = raw.BaseUnit?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(rawUnit))
            {
                errors.Add(new ProductImportErrorDetail("BaseUnitRequired"));
            }
            else
            {
                UnitOfMeasureResult? matchedUnit = null;
                if (unitByName.TryGetValue(rawUnit, out var byName))
                {
                    matchedUnit = byName;
                }
                else if (unitBySymbol.TryGetValue(rawUnit, out var bySymbol))
                {
                    matchedUnit = bySymbol;
                }

                if (matchedUnit is null)
                {
                    errors.Add(new ProductImportErrorDetail("BaseUnitNotFound", rawUnit));
                }
                else if (!matchedUnit.IsActive)
                {
                    errors.Add(new ProductImportErrorDetail("BaseUnitInactive", matchedUnit.Name));
                }
                else
                {
                    baseUnitId = matchedUnit.Id;
                }
            }

            decimal sellingPrice = 0m;
            if (!TryParseDecimal(raw.SellingPrice, out sellingPrice, out var sellingPriceMissing))
            {
                errors.Add(new ProductImportErrorDetail(sellingPriceMissing ? "SellingPriceRequired" : "SellingPriceInvalid"));
            }
            else if (sellingPrice < 0m)
            {
                errors.Add(new ProductImportErrorDetail("SellingPriceNegative"));
            }
            else if (GetDecimalScale(sellingPrice) > 2)
            {
                errors.Add(new ProductImportErrorDetail("SellingPricePrecision"));
            }

            decimal? defaultPurchasePrice = null;
            if (!string.IsNullOrWhiteSpace(raw.DefaultPurchasePrice))
            {
                if (!TryParseDecimal(raw.DefaultPurchasePrice, out var parsedPurchasePrice, out _))
                {
                    errors.Add(new ProductImportErrorDetail("PurchasePriceInvalid"));
                }
                else if (parsedPurchasePrice < 0m)
                {
                    errors.Add(new ProductImportErrorDetail("PurchasePriceNegative"));
                }
                else if (GetDecimalScale(parsedPurchasePrice) > 2)
                {
                    errors.Add(new ProductImportErrorDetail("PurchasePricePrecision"));
                }
                else
                {
                    defaultPurchasePrice = parsedPurchasePrice;
                }
            }

            var barcode = NormalizeOptional(raw.Barcode);
            if (barcode is not null)
            {
                if (barcode.Length > BarcodeMaxLength)
                {
                    errors.Add(new ProductImportErrorDetail("BarcodeTooLong"));
                }
                else if (seenBarcodes.TryGetValue(barcode, out var existingRow))
                {
                    errors.Add(new ProductImportErrorDetail("DuplicateBarcodeInFile", existingRow.ToString(CultureInfo.InvariantCulture)));
                }
            }

            var size = NormalizeOptional(raw.Size);
            if (size is not null && size.Length > SizeMaxLength)
            {
                errors.Add(new ProductImportErrorDetail("SizeTooLong"));
            }

            var color = NormalizeOptional(raw.Color);
            if (color is not null && color.Length > ColorMaxLength)
            {
                errors.Add(new ProductImportErrorDetail("ColorTooLong"));
            }

            if (errors.Count > 0)
            {
                resultsByRowNumber[raw.RowNumber] = BuildFailedRow(raw, errors);
                continue;
            }

            var nameKey = productName.ToUpperInvariant();
            if (!existingProductCache.TryGetValue(nameKey, out var existingProduct))
            {
                var lookup = await _catalog.FindProductByNameAsync(productName, cancellationToken);
                if (lookup.Outcome != CatalogOutcome.Succeeded)
                {
                    resultsByRowNumber[raw.RowNumber] = BuildFailedRow(raw, [new ProductImportErrorDetail("LoadLookupsFailed")]);
                    continue;
                }

                existingProduct = lookup.Value;
                existingProductCache[nameKey] = existingProduct;
            }

            var validated = new ValidatedRow(
                raw,
                productName,
                description,
                categoryId!.Value,
                brandId,
                new CreateVariantInput(
                    Sku: null,
                    SellingPrice: sellingPrice,
                    Barcode: barcode,
                    Size: size,
                    Color: color,
                    BaseUnitId: baseUnitId,
                    DefaultPurchasePrice: defaultPurchasePrice));

            if (existingProduct is not null)
            {
                var sameCategory = existingProduct.CategoryId == categoryId.Value;
                var sameBrand = existingProduct.BrandId == brandId;

                if (!sameCategory || !sameBrand)
                {
                    var brandDisplay = string.IsNullOrWhiteSpace(existingProduct.BrandName) ? "-" : existingProduct.BrandName;
                    var mismatchCode = !sameCategory && !sameBrand
                        ? "ProductNameMismatchBoth"
                        : !sameCategory
                            ? "ProductNameMismatchCategory"
                            : "ProductNameMismatchBrand";

                    var arg1 = mismatchCode == "ProductNameMismatchBrand" ? brandDisplay : existingProduct.CategoryDisplayPath;
                    var arg2 = mismatchCode == "ProductNameMismatchBoth" ? brandDisplay : null;

                    resultsByRowNumber[raw.RowNumber] = BuildFailedRow(raw, [new ProductImportErrorDetail(mismatchCode, arg1, arg2)]);
                    continue;
                }

                if (barcode is not null)
                {
                    seenBarcodes[barcode] = raw.RowNumber;
                }

                if (!existingProductGroups.TryGetValue(existingProduct.Id, out var existingRows))
                {
                    existingRows = [];
                    existingProductGroups[existingProduct.Id] = existingRows;
                    existingProductOrder.Add(existingProduct.Id);
                }

                existingRows.Add(validated);
                continue;
            }

            // New product: enforce consistent Category & Brand across all rows sharing the same Name in this file.
            if (fileGroupsByName.TryGetValue(nameKey, out var firstGroup))
            {
                if (firstGroup.CategoryId != categoryId.Value || firstGroup.BrandId != brandId)
                {
                    resultsByRowNumber[raw.RowNumber] = BuildFailedRow(
                        raw,
                        [new ProductImportErrorDetail("ProductNameConflictInFile", firstGroup.FirstRowNumber.ToString(CultureInfo.InvariantCulture))]);
                    continue;
                }
            }
            else
            {
                fileGroupsByName[nameKey] = (raw.RowNumber, categoryId.Value, brandId);
            }

            if (barcode is not null)
            {
                seenBarcodes[barcode] = raw.RowNumber;
            }

            if (!newProductGroups.TryGetValue(nameKey, out var groupRows))
            {
                groupRows = [];
                newProductGroups[nameKey] = groupRows;
                newProductGroupOrder.Add(nameKey);
            }

            groupRows.Add(validated);
        }

        var createdProductsCount = 0;
        var updatedProductsCount = 0;

        // 1) Create new products (grouped variants atomically)
        foreach (var nameKey in newProductGroupOrder)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var groupRows = newProductGroups[nameKey];
            var first = groupRows[0];
            var description = groupRows.Select(g => g.Description).FirstOrDefault(d => d is not null);
            var variantInputs = groupRows.Select(g => g.VariantInput).ToList();

            var createResult = await _catalog.CreateProductAsync(new CreateProductInput(
                first.ProductName,
                first.CategoryId,
                description,
                first.BrandId,
                variantInputs), cancellationToken);

            if (createResult.Outcome == CatalogOutcome.Succeeded)
            {
                createdProductsCount++;
                var createdProduct = await _catalog.GetProductAsync(createResult.Value, cancellationToken);
                var createdVariants = createdProduct.Outcome == CatalogOutcome.Succeeded && createdProduct.Value is not null
                    ? createdProduct.Value.Variants.ToList()
                    : [];

                var usedVariantIds = new HashSet<Guid>();
                foreach (var item in groupRows)
                {
                    CatalogVariantResult? matchedVariant = null;
                    if (!string.IsNullOrWhiteSpace(item.VariantInput.Barcode))
                    {
                        matchedVariant = createdVariants.FirstOrDefault(v =>
                            !usedVariantIds.Contains(v.Id)
                            && string.Equals(v.Barcode, item.VariantInput.Barcode, StringComparison.Ordinal));
                    }

                    matchedVariant ??= createdVariants.FirstOrDefault(v =>
                        !usedVariantIds.Contains(v.Id)
                        && string.Equals(v.Size, item.VariantInput.Size, StringComparison.Ordinal)
                        && string.Equals(v.Color, item.VariantInput.Color, StringComparison.Ordinal)
                        && v.SellingPrice == item.VariantInput.SellingPrice);

                    if (matchedVariant is not null)
                    {
                        usedVariantIds.Add(matchedVariant.Id);
                    }

                    resultsByRowNumber[item.Raw.RowNumber] = new ProductImportRowResult(
                        item.Raw.RowNumber,
                        item.Raw.ProductName?.Trim() ?? string.Empty,
                        item.Raw.Category?.Trim() ?? string.Empty,
                        NormalizeOptional(item.Raw.Brand),
                        item.Raw.BaseUnit?.Trim() ?? string.Empty,
                        item.VariantInput.SellingPrice.ToString("0.00", CultureInfo.InvariantCulture),
                        item.VariantInput.Barcode,
                        item.VariantInput.Size,
                        item.VariantInput.Color,
                        Succeeded: true,
                        CreatedProductId: createResult.Value,
                        GeneratedSku: matchedVariant?.Sku,
                        Errors: [],
                        AddedToExistingProduct: false);
                }
            }
            else
            {
                var mappedErrors = MapCatalogErrors(createResult.Errors, groupRows.Count);
                for (var i = 0; i < groupRows.Count; i++)
                {
                    var item = groupRows[i];
                    var rowErrors = mappedErrors.TryGetValue(i, out var specific) && specific.Count > 0
                        ? specific
                        : mappedErrors.TryGetValue(-1, out var shared) && shared.Count > 0
                            ? shared
                            : [new ProductImportErrorDetail("PersistenceFailed")];

                    resultsByRowNumber[item.Raw.RowNumber] = BuildFailedRow(item.Raw, rowErrors);
                }
            }
        }

        // 2) Add variants to existing matching products (per row so one failed variant doesn't block siblings)
        foreach (var existingProductId in existingProductOrder)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var groupRows = existingProductGroups[existingProductId];
            var addedAny = false;

            foreach (var item in groupRows)
            {
                var addResult = await _catalog.AddVariantAsync(existingProductId, item.VariantInput, cancellationToken);
                if (addResult.Outcome == CatalogOutcome.Succeeded)
                {
                    addedAny = true;
                    var variantDetail = await _catalog.GetVariantAsync(existingProductId, addResult.Value, cancellationToken);
                    var generatedSku = variantDetail.Outcome == CatalogOutcome.Succeeded
                        ? variantDetail.Value?.Sku
                        : null;

                    resultsByRowNumber[item.Raw.RowNumber] = new ProductImportRowResult(
                        item.Raw.RowNumber,
                        item.Raw.ProductName?.Trim() ?? string.Empty,
                        item.Raw.Category?.Trim() ?? string.Empty,
                        NormalizeOptional(item.Raw.Brand),
                        item.Raw.BaseUnit?.Trim() ?? string.Empty,
                        item.VariantInput.SellingPrice.ToString("0.00", CultureInfo.InvariantCulture),
                        item.VariantInput.Barcode,
                        item.VariantInput.Size,
                        item.VariantInput.Color,
                        Succeeded: true,
                        CreatedProductId: existingProductId,
                        GeneratedSku: generatedSku,
                        Errors: [],
                        AddedToExistingProduct: true);
                }
                else
                {
                    var rowErrors = addResult.Errors is { Count: > 0 }
                        ? addResult.Errors.Select(e => new ProductImportErrorDetail(e.Code, e.Field)).ToList()
                        : [new ProductImportErrorDetail("PersistenceFailed")];

                    resultsByRowNumber[item.Raw.RowNumber] = BuildFailedRow(item.Raw, rowErrors);
                }
            }

            if (addedAny)
            {
                updatedProductsCount++;
            }
        }

        var orderedResults = rows
            .Select(r => resultsByRowNumber[r.RowNumber])
            .OrderBy(r => r.RowNumber)
            .ToList();

        var succeededCount = orderedResults.Count(r => r.Succeeded);
        return new ProductImportReport(
            orderedResults.Count,
            succeededCount,
            orderedResults.Count - succeededCount,
            createdProductsCount,
            orderedResults,
            UpdatedProductsCount: updatedProductsCount);
    }

    private static Dictionary<int, List<ProductImportErrorDetail>> MapCatalogErrors(
        IReadOnlyList<CatalogError>? errors,
        int groupCount)
    {
        var result = new Dictionary<int, List<ProductImportErrorDetail>>();
        if (errors is null || errors.Count == 0)
        {
            return result;
        }

        foreach (var error in errors)
        {
            var rowIndex = ResolveVariantIndex(error.Field, groupCount);
            if (!result.TryGetValue(rowIndex, out var list))
            {
                list = [];
                result[rowIndex] = list;
            }

            list.Add(new ProductImportErrorDetail(error.Code, error.Field));
        }

        return result;
    }

    private static int ResolveVariantIndex(string? field, int groupCount)
    {
        if (string.IsNullOrWhiteSpace(field))
        {
            return -1;
        }

        const string prefix = "AdditionalVariants[";
        if (field.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var endIdx = field.IndexOf(']', prefix.Length);
            if (endIdx > prefix.Length
                && int.TryParse(field[prefix.Length..endIdx], NumberStyles.None, CultureInfo.InvariantCulture, out var extraIdx))
            {
                var actual = extraIdx + 1;
                return actual < groupCount ? actual : -1;
            }
        }

        return field.Equals("Barcode", StringComparison.OrdinalIgnoreCase)
            || field.Equals("Sku", StringComparison.OrdinalIgnoreCase)
            || field.Equals("SellingPrice", StringComparison.OrdinalIgnoreCase)
            || field.Equals("DefaultPurchasePrice", StringComparison.OrdinalIgnoreCase)
            || field.Equals("BaseUnitId", StringComparison.OrdinalIgnoreCase)
            ? 0
            : -1;
    }

    private static ProductImportRowResult BuildFailedRow(
        ProductImportRawRow raw,
        IReadOnlyList<ProductImportErrorDetail> errors) =>
        new(
            raw.RowNumber,
            raw.ProductName?.Trim() ?? string.Empty,
            raw.Category?.Trim() ?? string.Empty,
            NormalizeOptional(raw.Brand),
            raw.BaseUnit?.Trim() ?? string.Empty,
            raw.SellingPrice?.Trim() ?? string.Empty,
            NormalizeOptional(raw.Barcode),
            NormalizeOptional(raw.Size),
            NormalizeOptional(raw.Color),
            Succeeded: false,
            CreatedProductId: null,
            GeneratedSku: null,
            Errors: errors,
            AddedToExistingProduct: false);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormalizePathKey(string path) =>
        string.Join(" / ", path
            .Split(['/', '>', '\\', '›', '‹', '←', '→'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0));

    private static bool TryParseDecimal(string? raw, out decimal value, out bool isMissing)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(raw))
        {
            isMissing = true;
            return false;
        }

        isMissing = false;
        var normalized = NormalizeDigits(raw.Trim());

        if (normalized.Contains(',') && !normalized.Contains('.'))
        {
            var commaIndex = normalized.LastIndexOf(',');
            var digitsAfterComma = normalized.Length - commaIndex - 1;
            if (normalized.IndexOf(',') == commaIndex && digitsAfterComma is >= 1 and <= 2)
            {
                normalized = normalized.Replace(',', '.');
            }
        }

        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private static string NormalizeDigits(string input)
    {
        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch is >= '\u0660' and <= '\u0669')
            {
                sb.Append((char)('0' + (ch - '\u0660')));
            }
            else if (ch is >= '\u06F0' and <= '\u06F9')
            {
                sb.Append((char)('0' + (ch - '\u06F0')));
            }
            else
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    private static int GetDecimalScale(decimal value)
    {
        var normalized = value / 1.0000000000000000000000000000m;
        return (decimal.GetBits(normalized)[3] >> 16) & 0xff;
    }

    private sealed record ValidatedRow(
        ProductImportRawRow Raw,
        string ProductName,
        string? Description,
        Guid CategoryId,
        Guid? BrandId,
        CreateVariantInput VariantInput);
}
