using System.IO.Compression;
using System.Text;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Web.Services;

namespace ClothingStoreERP.UnitTests.Catalog;

public sealed class ProductImportTests
{
    [Fact]
    public void BuildTemplateAndParse_RoundTripsArabicAndEnglishWorkbooks()
    {
        var service = new ProductExcelService();
        var parentCatId = Guid.NewGuid();
        var catId = Guid.NewGuid();
        var brandId = Guid.NewGuid();
        var unitId = Guid.NewGuid();

        var categories = new List<CatalogCategoryResult>
        {
            new(parentCatId, "ملابس", null, null),
            new(catId, "تيشيرتات", parentCatId, "ملابس")
        };
        var brands = new List<CatalogBrandResult> { new(brandId, "Nike") };
        var units = new List<UnitOfMeasureResult> { new(unitId, "قطعة", "pc", false, true) };

        var arBytes = service.BuildTemplate(arabic: true, categories, brands, units);
        using var arStream = new MemoryStream(arBytes);
        var arParsed = service.Parse(arStream, "template.xlsx");

        Assert.True(arParsed.Succeeded);
        Assert.Equal(2, arParsed.Rows.Count);
        Assert.Equal("ملابس", arParsed.Rows[0].Category);
        Assert.Equal("Nike", arParsed.Rows[0].Brand);
        Assert.Equal("قطعة", arParsed.Rows[0].BaseUnit);
        Assert.Equal("250.00", arParsed.Rows[0].SellingPrice);
        Assert.Equal("M", arParsed.Rows[0].Size);
        Assert.Equal("L", arParsed.Rows[1].Size);

        var enBytes = service.BuildTemplate(arabic: false, categories, brands, units);
        using var enStream = new MemoryStream(enBytes);
        var enParsed = service.Parse(enStream, "template.xlsx");

        Assert.True(enParsed.Succeeded);
        Assert.Equal(2, enParsed.Rows.Count);
        Assert.Equal("Classic Cotton T-Shirt", enParsed.Rows[0].ProductName);

        // Verify the child category full path ("ملابس › تيشيرتات") is present in sheet2 Reference
        using var refStream = new MemoryStream(arBytes);
        using var archive = new ZipArchive(refStream, ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry("xl/worksheets/sheet2.xml")!.Open());
        var sheet2Xml = reader.ReadToEnd();
        Assert.Contains($"ملابس{CategoryHierarchy.PathSeparator}تيشيرتات", sheet2Xml);
    }

    [Fact]
    public void ParseXlsx_WithSharedStringsAndSkippedCells_MapsColumnsByReference()
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, "xl/workbook.xml", """
                <?xml version="1.0" encoding="UTF-8"?>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """);
            WriteEntry(archive, "xl/_rels/workbook.xml.rels", """
                <?xml version="1.0" encoding="UTF-8"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                </Relationships>
                """);
            WriteEntry(archive, "xl/sharedStrings.xml", """
                <?xml version="1.0" encoding="UTF-8"?>
                <sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" count="7" uniqueCount="7">
                  <si><t>ProductName</t></si>
                  <si><t>Category</t></si>
                  <si><t>BaseUnit</t></si>
                  <si><t>SellingPrice</t></si>
                  <si><t>Barcode</t></si>
                  <si><r><t>Polo </t></r><r><t>Shirt</t></r></si>
                  <si><t>Shirts</t></si>
                </sst>
                """);
            WriteEntry(archive, "xl/worksheets/sheet1.xml", """
                <?xml version="1.0" encoding="UTF-8"?>
                <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                  <sheetData>
                    <row r="1">
                      <c r="A1" t="s"><v>0</v></c>
                      <c r="C1" t="s"><v>1</v></c>
                      <c r="E1" t="s"><v>2</v></c>
                      <c r="F1" t="s"><v>3</v></c>
                      <c r="H1" t="s"><v>4</v></c>
                    </row>
                    <row r="2">
                      <c r="A2" t="s"><v>5</v></c>
                      <c r="C2" t="s"><v>6</v></c>
                      <c r="E2" t="inlineStr"><is><t>Piece</t></is></c>
                      <c r="F2"><v>199.5</v></c>
                      <c r="H2" t="str"><v>2001234567890</v></c>
                    </row>
                  </sheetData>
                </worksheet>
                """);
        }

        ms.Position = 0;
        var service = new ProductExcelService();
        var result = service.Parse(ms, "shared.xlsx");

        Assert.True(result.Succeeded);
        var row = Assert.Single(result.Rows);
        Assert.Equal(2, row.RowNumber);
        Assert.Equal("Polo Shirt", row.ProductName);
        Assert.Equal("Shirts", row.Category);
        Assert.Equal("Piece", row.BaseUnit);
        Assert.Equal("199.5", row.SellingPrice);
        Assert.Equal("2001234567890", row.Barcode);
    }

    [Fact]
    public void ParseCsv_SupportsUtf8BomSemicolonAndQuotedCommas()
    {
        var csv = "\uFEFFProductName;Description;Category;BaseUnit;SellingPrice\r\n\"Jacket, Winter\";\"Warm & light\";Outerwear;Piece;550.00\r\n";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));

        var service = new ProductExcelService();
        var result = service.Parse(stream, "products.csv");

        Assert.True(result.Succeeded);
        var row = Assert.Single(result.Rows);
        Assert.Equal("Jacket, Winter", row.ProductName);
        Assert.Equal("Outerwear", row.Category);
        Assert.Equal("550.00", row.SellingPrice);
    }

    [Fact]
    public void Parse_RejectsUnsupportedExtensionAndMissingHeaders()
    {
        var service = new ProductExcelService();

        using var txt = new MemoryStream(Encoding.UTF8.GetBytes("hello"));
        var badExt = service.Parse(txt, "products.txt");
        Assert.False(badExt.Succeeded);
        Assert.Equal("Catalog_Import_InvalidFileType", badExt.ErrorKey);

        using var badCsv = new MemoryStream(Encoding.UTF8.GetBytes("Foo,Bar\r\n1,2\r\n"));
        var badHeaders = service.Parse(badCsv, "bad.csv");
        Assert.False(badHeaders.Succeeded);
        Assert.Equal("Catalog_Import_InvalidHeaders", badHeaders.ErrorKey);
    }

    [Fact]
    public async Task ImportAsync_GroupsVariantsReportsFailuresAndHandlesPartialSuccess()
    {
        var fake = new StubCatalogUseCases();
        var menCat = fake.AddCategory("Men");
        var womenCat = fake.AddCategory("Women");
        var menShirts = fake.AddCategory("Shirts", menCat.Id, "Men");
        fake.AddCategory("Shirts", womenCat.Id, "Women");
        fake.AddBrand("Zara");
        fake.AddUnit("Piece", "pc", isActive: true);
        fake.AddUnit("OldUnit", "old", isActive: false);
        fake.ExistingBarcodes.Add("EXISTING-BC");

        var useCase = new ProductImportUseCase(fake);
        var rows = new List<ProductImportRawRow>
        {
            // Rows 2 & 3 -> grouped into ONE product with 2 variants (Arabic digits & comma decimal tested)
            new(2, "Basic Tee", "Cotton", "Men / Shirts", "Zara", "pc", "٢٠٠.٥٠", "100", "BC-1", "M", "Black"),
            new(3, "Basic Tee", null, "Men / Shirts", "Zara", "Piece", "210,00", null, "BC-2", "L", "White"),
            // Row 4 -> ambiguous leaf category name
            new(4, "Ambiguous Item", null, "Shirts", null, "pc", "100", null, null, null, null),
            // Row 5 -> duplicate barcode in file (matches row 2)
            new(5, "Dup BC Item", null, "Men", null, "pc", "100", null, "BC-1", null, null),
            // Row 6 -> inactive unit
            new(6, "Old Unit Item", null, "Men", null, "OldUnit", "100", null, null, null, null),
            // Row 7 -> unknown brand + negative price
            new(7, "Bad Item", null, "Men", "UnknownBrand", "pc", "-5", null, null, null, null),
            // Row 8 -> DB barcode conflict
            new(8, "Existing BC Item", null, "Men", null, "pc", "120", null, "EXISTING-BC", null, null),
            // Row 9 -> valid standalone product
            new(9, "Cap", null, "Women", null, "pc", "80", null, null, null, "Red")
        };

        var report = await useCase.ImportAsync(rows);

        Assert.Equal(8, report.TotalRows);
        Assert.Equal(3, report.SucceededRows);
        Assert.Equal(5, report.FailedRows);
        Assert.Equal(2, report.CreatedProductsCount);

        Assert.True(report.Rows[0].Succeeded);
        Assert.True(report.Rows[1].Succeeded);
        Assert.Equal(report.Rows[0].CreatedProductId, report.Rows[1].CreatedProductId);
        Assert.NotNull(report.Rows[0].GeneratedSku);
        Assert.NotNull(report.Rows[1].GeneratedSku);
        Assert.NotEqual(report.Rows[0].GeneratedSku, report.Rows[1].GeneratedSku);

        Assert.Contains(report.Rows[2].Errors, e => e.Code == "CategoryAmbiguous");
        Assert.Contains(report.Rows[3].Errors, e => e.Code == "DuplicateBarcodeInFile" && e.Argument == "2");
        Assert.Contains(report.Rows[4].Errors, e => e.Code == "BaseUnitInactive");
        Assert.Contains(report.Rows[5].Errors, e => e.Code == "BrandNotFound");
        Assert.Contains(report.Rows[5].Errors, e => e.Code == "SellingPriceNegative");
        Assert.Contains(report.Rows[6].Errors, e => e.Code == "BarcodeConflict");
        Assert.True(report.Rows[7].Succeeded);
    }

    [Fact]
    public async Task ImportAsync_AddsVariantWhenExistingMatchesAndRejectsMismatchOrFileConflict()
    {
        var fake = new StubCatalogUseCases();
        var menCat = fake.AddCategory("Men");
        var womenCat = fake.AddCategory("Women");
        var zara = fake.AddBrand("Zara");
        var nike = fake.AddBrand("Nike");
        fake.AddUnit("Piece", "pc", isActive: true);

        var existingId = fake.SeedExistingProduct("Classic Polo", menCat.Id, "Men", zara.Id, "Zara");
        var useCase = new ProductImportUseCase(fake);

        var rows = new List<ProductImportRawRow>
        {
            // Row 2: matches existing (Men + Zara) -> added as variant!
            new(2, "  classic polo  ", null, "Men", "Zara", "pc", "300", null, "POLO-NEW-1", "XL", "Green"),
            // Row 3: existing name, wrong Category -> rejected (ProductNameMismatchCategory)
            new(3, "Classic Polo", null, "Women", "Zara", "pc", "300", null, null, "M", "Red"),
            // Row 4: existing name, wrong Brand -> rejected (ProductNameMismatchBrand)
            new(4, "Classic Polo", null, "Men", "Nike", "pc", "300", null, null, "M", "Blue"),
            // Row 5: existing name, wrong Category AND Brand -> rejected (ProductNameMismatchBoth)
            new(5, "Classic Polo", null, "Women", "Nike", "pc", "300", null, null, "S", "White"),
            // Rows 6 & 7: new product name appears twice in same file with different Category -> row 6 succeeds, row 7 fails
            new(6, "Summer Hat", null, "Men", "Zara", "pc", "90", null, null, null, "Beige"),
            new(7, "summer hat", null, "Women", "Zara", "pc", "95", null, null, null, "Pink")
        };

        var report = await useCase.ImportAsync(rows);

        Assert.Equal(6, report.TotalRows);
        Assert.Equal(2, report.SucceededRows);
        Assert.Equal(4, report.FailedRows);
        Assert.Equal(1, report.CreatedProductsCount);
        Assert.Equal(1, report.UpdatedProductsCount);

        Assert.True(report.Rows[0].Succeeded);
        Assert.True(report.Rows[0].AddedToExistingProduct);
        Assert.Equal(existingId, report.Rows[0].CreatedProductId);
        Assert.NotNull(report.Rows[0].GeneratedSku);

        Assert.Contains(report.Rows[1].Errors, e => e.Code == "ProductNameMismatchCategory" && e.Argument == "Men");
        Assert.Contains(report.Rows[2].Errors, e => e.Code == "ProductNameMismatchBrand" && e.Argument == "Zara");
        Assert.Contains(report.Rows[3].Errors, e => e.Code == "ProductNameMismatchBoth" && e.Argument == "Men" && e.SecondaryArgument == "Zara");

        Assert.True(report.Rows[4].Succeeded);
        Assert.False(report.Rows[4].AddedToExistingProduct);
        Assert.Contains(report.Rows[5].Errors, e => e.Code == "ProductNameConflictInFile" && e.Argument == "6");
    }

    private static void WriteEntry(ZipArchive archive, string path, string content)
    {
        var entry = archive.CreateEntry(path);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private sealed class StubCatalogUseCases : ICatalogUseCases
    {
        private readonly List<CatalogCategoryResult> _categories = [];
        private readonly List<CatalogBrandResult> _brands = [];
        private readonly List<UnitOfMeasureResult> _units = [];
        private readonly Dictionary<Guid, CatalogProductResult> _products = [];
        public HashSet<string> ExistingBarcodes { get; } = new(StringComparer.Ordinal);

        public CatalogCategoryResult AddCategory(string name, Guid? parentId = null, string? parentName = null)
        {
            var cat = new CatalogCategoryResult(Guid.NewGuid(), name, parentId, parentName);
            _categories.Add(cat);
            return cat;
        }

        public CatalogBrandResult AddBrand(string name)
        {
            var brand = new CatalogBrandResult(Guid.NewGuid(), name);
            _brands.Add(brand);
            return brand;
        }
        public void AddUnit(string name, string? symbol, bool isActive) =>
            _units.Add(new UnitOfMeasureResult(Guid.NewGuid(), name, symbol, false, isActive));

        public Guid SeedExistingProduct(string name, Guid categoryId, string categoryDisplayPath, Guid? brandId, string? brandName)
        {
            var id = Guid.NewGuid();
            _products[id] = new CatalogProductResult(
                id, name, null, categoryId, categoryDisplayPath, brandId, brandName, true,
                [new CatalogVariantResult(Guid.NewGuid(), "EXIST-1", 250m, null, "M", "Black", true)],
                CategoryPath: categoryDisplayPath);
            return id;
        }

        public Task<CatalogResult<CatalogProductMatchResult?>> FindProductByNameAsync(string name, CancellationToken cancellationToken = default)
        {
            var key = name.Trim();
            var match = _products.Values.FirstOrDefault(p => p.Name.Trim().Equals(key, StringComparison.OrdinalIgnoreCase));
            return Task.FromResult(CatalogResult<CatalogProductMatchResult?>.Success(
                match is null
                    ? null
                    : new CatalogProductMatchResult(match.Id, match.Name, match.CategoryId, match.CategoryDisplayPath, match.BrandId, match.BrandName)));
        }

        public Task<CatalogResult<IReadOnlyList<CatalogCategoryResult>>> ListCategoriesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CatalogResult<IReadOnlyList<CatalogCategoryResult>>.Success(_categories));

        public Task<CatalogResult<IReadOnlyList<CatalogBrandResult>>> ListBrandsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CatalogResult<IReadOnlyList<CatalogBrandResult>>.Success(_brands));

        public Task<CatalogResult<IReadOnlyList<UnitOfMeasureResult>>> ListUnitsOfMeasureAsync(bool includeInactive = false, CancellationToken cancellationToken = default) =>
            Task.FromResult(CatalogResult<IReadOnlyList<UnitOfMeasureResult>>.Success(
                includeInactive ? _units : _units.Where(u => u.IsActive).ToList()));

        public Task<CatalogResult<Guid>> CreateProductAsync(CreateProductInput input, CancellationToken cancellationToken = default)
        {
            for (var i = 0; i < input.InitialVariants.Count; i++)
            {
                var v = input.InitialVariants[i];
                if (!string.IsNullOrWhiteSpace(v.Barcode) && ExistingBarcodes.Contains(v.Barcode.Trim()))
                {
                    var field = i == 0 ? "Barcode" : $"AdditionalVariants[{i - 1}].Barcode";
                    return Task.FromResult(CatalogResult<Guid>.Conflict("BarcodeConflict", field, "Duplicate barcode"));
                }
            }

            var id = Guid.NewGuid();
            var variants = input.InitialVariants
                .Select((v, idx) => new CatalogVariantResult(
                    Guid.NewGuid(),
                    $"SKU{idx + 1:D3}",
                    v.SellingPrice,
                    v.Barcode,
                    v.Size,
                    v.Color,
                    true,
                    v.DefaultPurchasePrice))
                .ToList();

            var cat = _categories.First(c => c.Id == input.CategoryId);
            _products[id] = new CatalogProductResult(id, input.Name, input.Description, input.CategoryId, cat.Name, input.BrandId, null, true, variants);
            return Task.FromResult(CatalogResult<Guid>.Success(id));
        }

        public Task<CatalogResult<CatalogProductResult>> GetProductAsync(Guid productId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_products.TryGetValue(productId, out var p)
                ? CatalogResult<CatalogProductResult>.Success(p)
                : CatalogResult<CatalogProductResult>.NotFound("ProductNotFound"));

        public Task<CatalogResult> UpdateProductAsync(UpdateProductInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> ActivateProductAsync(Guid productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> DeactivateProductAsync(Guid productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult<Guid>> AddVariantAsync(Guid productId, CreateVariantInput input, CancellationToken cancellationToken = default)
        {
            if (!_products.TryGetValue(productId, out var existing))
            {
                return Task.FromResult(CatalogResult<Guid>.NotFound("ProductNotFound"));
            }

            if (!string.IsNullOrWhiteSpace(input.Barcode) && ExistingBarcodes.Contains(input.Barcode.Trim()))
            {
                return Task.FromResult(CatalogResult<Guid>.Conflict("BarcodeConflict", "Barcode", "Duplicate barcode"));
            }

            var variant = new CatalogVariantResult(
                Guid.NewGuid(),
                $"VAR{existing.Variants.Count + 1:D3}",
                input.SellingPrice,
                input.Barcode,
                input.Size,
                input.Color,
                true,
                input.DefaultPurchasePrice);

            _products[productId] = existing with { Variants = [.. existing.Variants, variant] };
            return Task.FromResult(CatalogResult<Guid>.Success(variant.Id));
        }

        public Task<CatalogResult<CatalogVariantDetailResult>> GetVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default)
        {
            if (!_products.TryGetValue(productId, out var product))
            {
                return Task.FromResult(CatalogResult<CatalogVariantDetailResult>.NotFound("ProductNotFound"));
            }

            var variant = product.Variants.FirstOrDefault(v => v.Id == variantId);
            if (variant is null)
            {
                return Task.FromResult(CatalogResult<CatalogVariantDetailResult>.NotFound("VariantNotFound"));
            }

            return Task.FromResult(CatalogResult<CatalogVariantDetailResult>.Success(new CatalogVariantDetailResult(
                variant.Id, product.Id, product.Name, product.IsActive, variant.Sku, variant.SellingPrice,
                variant.Barcode, variant.Size, variant.Color, variant.IsActive, variant.DefaultPurchasePrice)));
        }
        public Task<CatalogResult> UpdateVariantAsync(UpdateVariantInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> ActivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> DeactivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult<Guid>> CreateCategoryAsync(string name, Guid? parentCategoryId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> UpdateCategoryNameAsync(Guid categoryId, string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> DeleteCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult<Guid>> CreateBrandAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> UpdateBrandNameAsync(Guid brandId, string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> DeleteBrandAsync(Guid brandId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult<Guid>> CreateUnitOfMeasureAsync(CreateUnitOfMeasureInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult<UnitOfMeasureResult>> GetUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> UpdateUnitOfMeasureAsync(UpdateUnitOfMeasureInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> DeleteUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> ActivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> DeactivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult<Guid>> AddVariantUnitAsync(CreateProductVariantUnitInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> UpdateVariantUnitAsync(UpdateProductVariantUnitInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> ActivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> DeactivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult> DeleteVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsAsync(Guid productVariantId, bool includeInactive = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
