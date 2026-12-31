using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ClothingStoreERP.Application.Catalog;

namespace ClothingStoreERP.Web.Services;

public sealed record ProductSpreadsheetParseResult(
    bool Succeeded,
    IReadOnlyList<ProductImportRawRow> Rows,
    string? ErrorKey = null);

public interface IProductExcelService
{
    ProductSpreadsheetParseResult Parse(Stream stream, string fileName);

    byte[] BuildTemplate(
        bool arabic,
        IReadOnlyList<CatalogCategoryResult> categories,
        IReadOnlyList<CatalogBrandResult> brands,
        IReadOnlyList<UnitOfMeasureResult> units);
}

public sealed class ProductExcelService : IProductExcelService
{
    private const int MaxDataRows = 5_000;
    private const long MaxUncompressedXmlBytes = 50L * 1024 * 1024; // 50 MB guard

    private static readonly XNamespace MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PkgRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static readonly Dictionary<string, string> HeaderAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        // ProductName
        ["productname"] = "ProductName",
        ["product name"] = "ProductName",
        ["name"] = "ProductName",
        ["product"] = "ProductName",
        ["اسم المنتج"] = "ProductName",
        ["المنتج"] = "ProductName",
        ["اسم الصنف"] = "ProductName",
        ["الصنف"] = "ProductName",
        ["الاسم"] = "ProductName",

        // Description
        ["description"] = "Description",
        ["desc"] = "Description",
        ["الوصف"] = "Description",
        ["وصف"] = "Description",

        // Category
        ["category"] = "Category",
        ["categoryname"] = "Category",
        ["category name"] = "Category",
        ["التصنيف"] = "Category",
        ["الفئة"] = "Category",
        ["اسم التصنيف"] = "Category",
        ["مجموعة الصنف"] = "Category",
        ["مجموعة الأصناف"] = "Category",
        ["مجموعة الاصناف"] = "Category",
        ["المجموعة"] = "Category",
        ["اسم المجموعة"] = "Category",

        // Brand
        ["brand"] = "Brand",
        ["brandname"] = "Brand",
        ["brand name"] = "Brand",
        ["العلامة التجارية"] = "Brand",
        ["البراند"] = "Brand",
        ["الماركة"] = "Brand",

        // BaseUnit
        ["baseunit"] = "BaseUnit",
        ["base unit"] = "BaseUnit",
        ["unit"] = "BaseUnit",
        ["unitofmeasure"] = "BaseUnit",
        ["uom"] = "BaseUnit",
        ["الوحدة الأساسية"] = "BaseUnit",
        ["الوحدة الاساسية"] = "BaseUnit",
        ["الوحدة"] = "BaseUnit",
        ["وحدة القياس"] = "BaseUnit",

        // SellingPrice
        ["sellingprice"] = "SellingPrice",
        ["selling price"] = "SellingPrice",
        ["price"] = "SellingPrice",
        ["saleprice"] = "SellingPrice",
        ["سعر البيع"] = "SellingPrice",
        ["السعر"] = "SellingPrice",

        // DefaultPurchasePrice
        ["defaultpurchaseprice"] = "DefaultPurchasePrice",
        ["default purchase price"] = "DefaultPurchasePrice",
        ["purchaseprice"] = "DefaultPurchasePrice",
        ["purchase price"] = "DefaultPurchasePrice",
        ["cost"] = "DefaultPurchasePrice",
        ["سعر الشراء الافتراضي"] = "DefaultPurchasePrice",
        ["سعر الشراء"] = "DefaultPurchasePrice",

        // Barcode
        ["barcode"] = "Barcode",
        ["ean"] = "Barcode",
        ["الباركود"] = "Barcode",
        ["باركود"] = "Barcode",

        // Size
        ["size"] = "Size",
        ["المقاس"] = "Size",
        ["مقاس"] = "Size",

        // Color
        ["color"] = "Color",
        ["colour"] = "Color",
        ["اللون"] = "Color",
        ["لون"] = "Color"
    };

    public ProductSpreadsheetParseResult Parse(Stream stream, string fileName)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var extension = Path.GetExtension(fileName)?.ToLowerInvariant();
        if (extension is ".xlsx")
        {
            return ParseXlsx(stream);
        }

        if (extension is ".csv")
        {
            return ParseCsv(stream);
        }

        return new ProductSpreadsheetParseResult(false, [], "Catalog_Import_InvalidFileType");
    }

    private static ProductSpreadsheetParseResult ParseXlsx(Stream stream)
    {
        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);

            var sharedStrings = LoadSharedStrings(archive);
            var sheetEntry = ResolveFirstWorksheetEntry(archive);
            if (sheetEntry is null)
            {
                return new ProductSpreadsheetParseResult(false, [], "Catalog_Import_InvalidFile");
            }

            var sheetDoc = LoadXmlDocument(sheetEntry);
            var sheetData = sheetDoc.Root?.Element(MainNs + "sheetData");
            if (sheetData is null)
            {
                return new ProductSpreadsheetParseResult(false, [], "Catalog_Import_EmptyFile");
            }

            var tableRows = new List<(int RowNumber, Dictionary<int, string> Cells)>();
            foreach (var rowEl in sheetData.Elements(MainNs + "row"))
            {
                var rowNumAttr = rowEl.Attribute("r")?.Value;
                var rowNumber = int.TryParse(rowNumAttr, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedRow)
                    ? parsedRow
                    : tableRows.Count + 1;

                var cells = new Dictionary<int, string>();
                var fallbackCol = 0;
                foreach (var cellEl in rowEl.Elements(MainNs + "c"))
                {
                    var cellRef = cellEl.Attribute("r")?.Value;
                    var colIndex = !string.IsNullOrWhiteSpace(cellRef)
                        ? ParseColumnIndex(cellRef)
                        : fallbackCol;
                    fallbackCol = colIndex + 1;

                    var cellValue = ReadCellValue(cellEl, sharedStrings);
                    if (!string.IsNullOrEmpty(cellValue))
                    {
                        cells[colIndex] = cellValue;
                    }
                }

                if (cells.Count > 0)
                {
                    tableRows.Add((rowNumber, cells));
                }
            }

            return MapTableRows(tableRows);
        }
        catch (InvalidDataException)
        {
            return new ProductSpreadsheetParseResult(false, [], "Catalog_Import_InvalidFile");
        }
        catch (XmlException)
        {
            return new ProductSpreadsheetParseResult(false, [], "Catalog_Import_InvalidFile");
        }
    }

    private static ProductSpreadsheetParseResult ParseCsv(Stream stream)
    {
        try
        {
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
            var content = reader.ReadToEnd();
            if (string.IsNullOrWhiteSpace(content))
            {
                return new ProductSpreadsheetParseResult(false, [], "Catalog_Import_EmptyFile");
            }

            var delimiter = DetectCsvDelimiter(content);
            var rawLines = ParseCsvRecords(content, delimiter);
            var tableRows = new List<(int RowNumber, Dictionary<int, string> Cells)>();

            for (var i = 0; i < rawLines.Count; i++)
            {
                var fields = rawLines[i];
                var cells = new Dictionary<int, string>();
                for (var c = 0; c < fields.Count; c++)
                {
                    var value = fields[c];
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        cells[c] = value.Trim();
                    }
                }

                if (cells.Count > 0)
                {
                    tableRows.Add((i + 1, cells));
                }
            }

            return MapTableRows(tableRows);
        }
        catch (DecoderFallbackException)
        {
            return new ProductSpreadsheetParseResult(false, [], "Catalog_Import_InvalidFile");
        }
    }

    private static ProductSpreadsheetParseResult MapTableRows(List<(int RowNumber, Dictionary<int, string> Cells)> tableRows)
    {
        if (tableRows.Count == 0)
        {
            return new ProductSpreadsheetParseResult(false, [], "Catalog_Import_EmptyFile");
        }

        var headerRow = tableRows[0];
        var columnMap = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (colIndex, headerText) in headerRow.Cells)
        {
            var normalized = headerText.Trim();
            if (HeaderAliases.TryGetValue(normalized, out var canonical) && !columnMap.ContainsKey(canonical))
            {
                columnMap[canonical] = colIndex;
            }
        }

        // Require at least ProductName and SellingPrice or Category header to recognize the file layout.
        if (!columnMap.ContainsKey("ProductName")
            || (!columnMap.ContainsKey("Category") && !columnMap.ContainsKey("SellingPrice")))
        {
            return new ProductSpreadsheetParseResult(false, [], "Catalog_Import_InvalidHeaders");
        }

        var dataRows = tableRows.Skip(1).ToList();
        if (dataRows.Count == 0)
        {
            return new ProductSpreadsheetParseResult(false, [], "Catalog_Import_EmptyFile");
        }

        if (dataRows.Count > MaxDataRows)
        {
            return new ProductSpreadsheetParseResult(false, [], "Catalog_Import_TooManyRows");
        }

        string? GetValue(Dictionary<int, string> cells, string key) =>
            columnMap.TryGetValue(key, out var col) && cells.TryGetValue(col, out var val) ? val : null;

        var rows = dataRows
            .Select(r => new ProductImportRawRow(
                RowNumber: r.RowNumber,
                ProductName: GetValue(r.Cells, "ProductName"),
                Description: GetValue(r.Cells, "Description"),
                Category: GetValue(r.Cells, "Category"),
                Brand: GetValue(r.Cells, "Brand"),
                BaseUnit: GetValue(r.Cells, "BaseUnit"),
                SellingPrice: GetValue(r.Cells, "SellingPrice"),
                DefaultPurchasePrice: GetValue(r.Cells, "DefaultPurchasePrice"),
                Barcode: GetValue(r.Cells, "Barcode"),
                Size: GetValue(r.Cells, "Size"),
                Color: GetValue(r.Cells, "Color")))
            .ToList();

        return new ProductSpreadsheetParseResult(true, rows);
    }

    public byte[] BuildTemplate(
        bool arabic,
        IReadOnlyList<CatalogCategoryResult> categories,
        IReadOnlyList<CatalogBrandResult> brands,
        IReadOnlyList<UnitOfMeasureResult> units)
    {
        var orderedCategories = CategoryHierarchy.WithPathsAndHierarchy(categories);
        var activeUnits = units.Where(u => u.IsActive).OrderBy(u => u.Name).ToList();

        var sampleCategory = orderedCategories.FirstOrDefault()?.DisplayPath ?? (arabic ? "ملابس" : "Clothing");
        var sampleBrand = brands.FirstOrDefault()?.Name ?? string.Empty;
        var sampleUnit = activeUnits.FirstOrDefault()?.Name ?? (arabic ? "قطعة" : "Piece");

        var headers = arabic
            ? new[] { "اسم الصنف", "الوصف", "مجموعة الصنف", "العلامة التجارية", "الوحدة الأساسية", "سعر البيع", "سعر الشراء الافتراضي", "الباركود", "المقاس", "اللون" }
            : new[] { "ProductName", "Description", "Category", "Brand", "BaseUnit", "SellingPrice", "DefaultPurchasePrice", "Barcode", "Size", "Color" };

        var sampleName = arabic ? "تيشيرت قطن كلاسيك" : "Classic Cotton T-Shirt";
        var sampleDesc = arabic ? "خامة قطن 100%" : "100% cotton";

        var productSheetRows = new List<IReadOnlyList<string>>
        {
            headers,
            new[] { sampleName, sampleDesc, sampleCategory, sampleBrand, sampleUnit, "250.00", "150.00", "", "M", arabic ? "أسود" : "Black" },
            new[] { sampleName, sampleDesc, sampleCategory, sampleBrand, sampleUnit, "260.00", "155.00", "", "L", arabic ? "أبيض" : "White" }
        };

        var refHeaders = arabic
            ? new[] { "مجموعات الأصناف المتاحة (استخدمي المسار الكامل)", "العلامات التجارية المتاحة", "الوحدات النشطة المتاحة" }
            : new[] { "Available Categories (use full path)", "Available Brands", "Available Active Units" };

        var refCount = Math.Max(orderedCategories.Count, Math.Max(brands.Count, activeUnits.Count));
        var refSheetRows = new List<IReadOnlyList<string>> { refHeaders };
        for (var i = 0; i < refCount; i++)
        {
            refSheetRows.Add([
                i < orderedCategories.Count ? orderedCategories[i].DisplayPath : string.Empty,
                i < brands.Count ? brands[i].Name : string.Empty,
                i < activeUnits.Count ? activeUnits[i].Name : string.Empty
            ]);
        }

        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteZipEntry(archive, "[Content_Types].xml", BuildContentTypesXml());
            WriteZipEntry(archive, "_rels/.rels", BuildRootRelsXml());
            WriteZipEntry(archive, "xl/workbook.xml", BuildWorkbookXml(
                arabic ? "الأصناف" : "Products",
                arabic ? "مرجع البيانات" : "Reference"));
            WriteZipEntry(archive, "xl/_rels/workbook.xml.rels", BuildWorkbookRelsXml());
            WriteZipEntry(archive, "xl/styles.xml", BuildStylesXml());
            WriteZipEntry(archive, "xl/worksheets/sheet1.xml", BuildWorksheetXml(productSheetRows, [24, 24, 26, 18, 16, 14, 20, 18, 12, 14], rightToLeft: arabic));
            WriteZipEntry(archive, "xl/worksheets/sheet2.xml", BuildWorksheetXml(refSheetRows, [36, 26, 26], rightToLeft: arabic));
        }

        return ms.ToArray();
    }

    private static List<string> LoadSharedStrings(ZipArchive archive)
    {
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return [];
        }

        var doc = LoadXmlDocument(entry);
        var strings = new List<string>();
        foreach (var si in doc.Root?.Elements(MainNs + "si") ?? [])
        {
            var sb = new StringBuilder();
            foreach (var t in si.Descendants(MainNs + "t"))
            {
                sb.Append(t.Value);
            }
            strings.Add(sb.ToString());
        }

        return strings;
    }

    private static ZipArchiveEntry? ResolveFirstWorksheetEntry(ZipArchive archive)
    {
        var workbookEntry = archive.GetEntry("xl/workbook.xml");
        var relsEntry = archive.GetEntry("xl/_rels/workbook.xml.rels");
        if (workbookEntry is not null && relsEntry is not null)
        {
            var wbDoc = LoadXmlDocument(workbookEntry);
            var firstSheet = wbDoc.Root?.Element(MainNs + "sheets")?.Elements(MainNs + "sheet").FirstOrDefault();
            var relId = firstSheet?.Attribute(RelNs + "id")?.Value;
            if (!string.IsNullOrWhiteSpace(relId))
            {
                var relsDoc = LoadXmlDocument(relsEntry);
                var target = relsDoc.Root?.Elements(PkgRelNs + "Relationship")
                    .FirstOrDefault(r => r.Attribute("Id")?.Value == relId)?
                    .Attribute("Target")?.Value;

                if (!string.IsNullOrWhiteSpace(target))
                {
                    var normalizedTarget = target.Replace('\\', '/').TrimStart('/');
                    if (!normalizedTarget.StartsWith("xl/", StringComparison.OrdinalIgnoreCase))
                    {
                        normalizedTarget = $"xl/{normalizedTarget}";
                    }

                    var matched = archive.GetEntry(normalizedTarget);
                    if (matched is not null)
                    {
                        return matched;
                    }
                }
            }
        }

        return archive.GetEntry("xl/worksheets/sheet1.xml");
    }

    private static XDocument LoadXmlDocument(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxUncompressedXmlBytes)
        {
            throw new InvalidDataException("XML entry exceeds the maximum permitted size.");
        }

        using var entryStream = entry.Open();
        using var bounded = new MemoryStream();
        var buffer = new byte[16 * 1024];
        long total = 0;
        int read;
        while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > MaxUncompressedXmlBytes)
            {
                throw new InvalidDataException("Decompressed XML entry exceeds the maximum permitted size.");
            }
            bounded.Write(buffer, 0, read);
        }

        bounded.Position = 0;
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        };
        using var xmlReader = XmlReader.Create(bounded, settings);
        return XDocument.Load(xmlReader);
    }

    private static string ReadCellValue(XElement cellEl, List<string> sharedStrings)
    {
        var type = cellEl.Attribute("t")?.Value;
        if (type == "s")
        {
            var rawIdx = cellEl.Element(MainNs + "v")?.Value;
            if (int.TryParse(rawIdx, NumberStyles.None, CultureInfo.InvariantCulture, out var idx)
                && idx >= 0 && idx < sharedStrings.Count)
            {
                return sharedStrings[idx];
            }
            return string.Empty;
        }

        if (type == "inlineStr")
        {
            var isEl = cellEl.Element(MainNs + "is");
            if (isEl is null)
            {
                return string.Empty;
            }
            var sb = new StringBuilder();
            foreach (var t in isEl.Descendants(MainNs + "t"))
            {
                sb.Append(t.Value);
            }
            return sb.ToString();
        }

        return cellEl.Element(MainNs + "v")?.Value ?? string.Empty;
    }

    private static int ParseColumnIndex(string cellReference)
    {
        var index = 0;
        foreach (var ch in cellReference)
        {
            if (ch is >= 'A' and <= 'Z')
            {
                index = index * 26 + (ch - 'A' + 1);
            }
            else if (ch is >= 'a' and <= 'z')
            {
                index = index * 26 + (ch - 'a' + 1);
            }
            else
            {
                break;
            }
        }

        return Math.Max(0, index - 1);
    }

    private static char DetectCsvDelimiter(string content)
    {
        var firstLineEnd = content.IndexOfAny(['\r', '\n']);
        var header = firstLineEnd >= 0 ? content[..firstLineEnd] : content;
        var commas = header.Count(c => c == ',');
        var semicolons = header.Count(c => c == ';');
        return semicolons > commas ? ';' : ',';
    }

    private static List<List<string>> ParseCsvRecords(string content, char delimiter)
    {
        var records = new List<List<string>>();
        var currentRow = new List<string>();
        var currentField = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        currentField.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    currentField.Append(ch);
                }
            }
            else if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == delimiter)
            {
                currentRow.Add(currentField.ToString());
                currentField.Clear();
            }
            else if (ch is '\r' or '\n')
            {
                if (ch == '\r' && i + 1 < content.Length && content[i + 1] == '\n')
                {
                    i++;
                }
                currentRow.Add(currentField.ToString());
                currentField.Clear();
                records.Add(currentRow);
                currentRow = [];
            }
            else
            {
                currentField.Append(ch);
            }
        }

        if (currentField.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(currentField.ToString());
            records.Add(currentRow);
        }

        return records;
    }

    private static void WriteZipEntry(ZipArchive archive, string entryPath, string xmlContent)
    {
        var entry = archive.CreateEntry(entryPath, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(xmlContent);
    }

    private static string BuildContentTypesXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Default Extension="xml" ContentType="application/xml"/>
          <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
          <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
          <Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
          <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
        </Types>
        """;

    private static string BuildRootRelsXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
        </Relationships>
        """;

    private static string BuildWorkbookXml(string sheet1Name, string sheet2Name)
    {
        var s1 = XmlEscape(sheet1Name);
        var s2 = XmlEscape(sheet2Name);
        return $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <sheets>
                <sheet name="{s1}" sheetId="1" r:id="rId1"/>
                <sheet name="{s2}" sheetId="2" r:id="rId2"/>
              </sheets>
            </workbook>
            """;
    }

    private static string BuildWorkbookRelsXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
          <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet2.xml"/>
          <Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
        </Relationships>
        """;

    private static string BuildStylesXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <fonts count="2">
            <font><sz val="11"/><name val="Calibri"/></font>
            <font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font>
          </fonts>
          <fills count="3">
            <fill><patternFill patternType="none"/></fill>
            <fill><patternFill patternType="gray125"/></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FF1F4E79"/></patternFill></fill>
          </fills>
          <borders count="1">
            <border><left/><right/><top/><bottom/><diagonal/></border>
          </borders>
          <cellStyleXfs count="1">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0"/>
          </cellStyleXfs>
          <cellXfs count="2">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
            <xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/>
          </cellXfs>
        </styleSheet>
        """;

    private static string BuildWorksheetXml(
        IReadOnlyList<IReadOnlyList<string>> rows,
        IReadOnlyList<double> columnWidths,
        bool rightToLeft)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        sb.Append($"<sheetViews><sheetView workbookViewId=\"0\" rightToLeft=\"{(rightToLeft ? "1" : "0")}\"/></sheetViews>");

        sb.Append("<cols>");
        for (var i = 0; i < columnWidths.Count; i++)
        {
            var colNum = i + 1;
            sb.Append($"<col min=\"{colNum}\" max=\"{colNum}\" width=\"{columnWidths[i].ToString(CultureInfo.InvariantCulture)}\" customWidth=\"1\"/>");
        }
        sb.Append("</cols>");

        sb.Append("<sheetData>");
        for (var r = 0; r < rows.Count; r++)
        {
            var rowNumber = r + 1;
            var isHeader = r == 0;
            sb.Append($"<row r=\"{rowNumber}\">");
            var row = rows[r];
            for (var c = 0; c < row.Count; c++)
            {
                var cellRef = $"{GetColumnName(c)}{rowNumber}";
                var styleAttr = isHeader ? " s=\"1\"" : string.Empty;
                var val = XmlEscape(row[c]);
                sb.Append($"<c r=\"{cellRef}\" t=\"inlineStr\"{styleAttr}><is><t xml:space=\"preserve\">{val}</t></is></c>");
            }
            sb.Append("</row>");
        }
        sb.Append("</sheetData></worksheet>");
        return sb.ToString();
    }

    private static string GetColumnName(int colIndex)
    {
        var n = colIndex + 1;
        var name = string.Empty;
        while (n > 0)
        {
            var mod = (n - 1) % 26;
            name = (char)('A' + mod) + name;
            n = (n - mod) / 26;
        }
        return name;
    }

    private static string XmlEscape(string value) =>
        new XText(value ?? string.Empty).ToString();
}
