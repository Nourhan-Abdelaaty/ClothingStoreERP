using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Web.Localization;
using ClothingStoreERP.Web.Resources;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Services;

public interface IPurchasingExcelService
{
    byte[] BuildInvoiceWorkbook(PurchaseInvoiceDetailResult invoice, IStringLocalizer<SharedResource> localizer, bool rightToLeft);
    byte[] BuildReturnWorkbook(PurchaseReturnDetailResult purchaseReturn, IStringLocalizer<SharedResource> localizer, bool rightToLeft);
    byte[] BuildPaymentReceiptWorkbook(SupplierPaymentResult payment, IStringLocalizer<SharedResource> localizer, bool rightToLeft);
    byte[] BuildSupplierStatementWorkbook(SupplierStatementResult statement, IStringLocalizer<SharedResource> localizer, bool rightToLeft);
}

/// <summary>
/// Zero-dependency OpenXML (.xlsx) workbook generator for Purchasing exports,
/// matching the repository's ProductExcelService pattern with native RTL and numeric cells.
/// </summary>
public sealed class PurchasingExcelService : IPurchasingExcelService
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private const int StyleDefault = 0;
    private const int StyleHeader = 1;
    private const int StyleMoney = 2;
    private const int StyleQty = 3;
    private const int StyleSectionTitle = 4;
    private const int StyleLabelBold = 5;
    private const int StyleMoneyBold = 6;

    public byte[] BuildInvoiceWorkbook(
        PurchaseInvoiceDetailResult invoice,
        IStringLocalizer<SharedResource> localizer,
        bool rightToLeft)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(localizer);

        var summaryRows = new List<ExcelRow>
        {
            ExcelRow.Header(localizer["Purchasing_Field"].Value, localizer["Purchasing_Value"].Value),
            ExcelRow.KeyValue(localizer["Purchasing_SystemInvoiceNumber"].Value, invoice.InvoiceNumber),
            ExcelRow.KeyValue(localizer["Purchasing_SupplierInvoiceNumber"].Value, invoice.SupplierInvoiceNumber ?? "-"),
            ExcelRow.KeyValue(localizer["Purchasing_Supplier"].Value, invoice.SupplierName),
            ExcelRow.KeyValue(localizer["Inventory_Warehouse"].Value, FormatWarehouse(invoice.WarehouseName, invoice.WarehouseCode)),
            ExcelRow.KeyValue(localizer["Purchasing_InvoiceDate"].Value, invoice.InvoiceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ExcelRow.KeyValue(localizer["Purchasing_Status"].Value, localizer[$"Purchasing_Status_{invoice.Status}"].Value),
            ExcelRow.KeyMoney(localizer["Purchasing_Subtotal"].Value, invoice.Subtotal),
            ExcelRow.KeyMoney(localizer["Purchasing_DiscountAmount"].Value, invoice.DiscountAmount),
            ExcelRow.KeyMoney(localizer["Purchasing_FinalTotal"].Value, invoice.FinalTotal, bold: true),
            ExcelRow.KeyMoney(localizer["Purchasing_TotalReturned"].Value, invoice.TotalReturned),
            ExcelRow.KeyMoney(localizer["Purchasing_TotalPaid"].Value, invoice.TotalPaid),
            ExcelRow.KeyMoney(localizer["Purchasing_SettleCredit"].Value, invoice.TotalCreditSettled),
            ExcelRow.KeyMoney(localizer["Purchasing_RemainingBalance"].Value, invoice.Status == PurchaseInvoiceStatus.Approved ? invoice.RemainingBalance : 0m, bold: true),
            ExcelRow.KeyValue(localizer["Purchasing_Notes"].Value, invoice.Notes ?? "-")
        };

        var lineRows = new List<ExcelRow>
        {
            ExcelRow.Header(
                localizer["Catalog_Sku"].Value,
                localizer["Catalog_Product"].Value,
                localizer["Purchasing_Unit"].Value,
                localizer["Purchasing_Quantity"].Value,
                localizer["Purchasing_AcceptedQuantity"].Value,
                localizer["Purchasing_RejectedQuantity"].Value,
                localizer["Purchasing_UnitPurchasePrice"].Value,
                localizer["Purchasing_LineTotal"].Value,
                localizer["Purchasing_AlreadyReturned"].Value,
                localizer["Purchasing_RejectionReason"].Value)
        };

        foreach (var line in invoice.Lines)
        {
            lineRows.Add(new ExcelRow([
                ExcelCell.Text(line.SkuSnapshot),
                ExcelCell.Text(line.ProductName),
                ExcelCell.Text(line.UnitNameSnapshot ?? "-"),
                ExcelCell.Qty(line.Quantity),
                ExcelCell.Qty(line.AcceptedQuantity),
                ExcelCell.Qty(line.RejectedQuantity),
                ExcelCell.Money(line.UnitPurchasePrice),
                ExcelCell.Money(line.LineTotal),
                ExcelCell.Qty(line.AlreadyReturnedQuantity),
                ExcelCell.Text(line.RejectionReason ?? "-")
            ]));
        }

        var paymentRows = new List<ExcelRow>
        {
            ExcelRow.Header(
                localizer["Purchasing_PaymentNumber"].Value,
                localizer["Purchasing_PaymentDate"].Value,
                localizer["Purchasing_PaymentMethod"].Value,
                localizer["Purchasing_PaymentAmount"].Value,
                localizer["Purchasing_Status"].Value,
                localizer["Purchasing_ReferenceNumber"].Value,
                localizer["Purchasing_Notes"].Value)
        };

        foreach (var p in invoice.Payments)
        {
            paymentRows.Add(new ExcelRow([
                ExcelCell.Text(p.PaymentNumber),
                ExcelCell.Text(p.PaymentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ExcelCell.Text(localizer[$"Purchasing_PaymentMethod_{p.PaymentMethod}"].Value),
                ExcelCell.Money(p.Amount),
                ExcelCell.Text(localizer[$"Purchasing_PaymentStatus_{p.Status}"].Value),
                ExcelCell.Text(p.ReferenceNumber ?? "-"),
                ExcelCell.Text(p.Status == SupplierPaymentStatus.Voided && !string.IsNullOrWhiteSpace(p.VoidReason) ? p.VoidReason : p.Notes ?? "-")
            ]));
        }

        return BuildWorkbook([
            new ExcelSheet(localizer["Purchasing_InvoiceDetails"].Value, summaryRows, [30, 38], rightToLeft),
            new ExcelSheet(localizer["Purchasing_InvoiceLines"].Value, lineRows, [18, 30, 14, 12, 12, 12, 16, 16, 14, 24], rightToLeft),
            new ExcelSheet(localizer["Purchasing_PaymentsTitle"].Value, paymentRows, [22, 14, 18, 16, 14, 20, 28], rightToLeft)
        ]);
    }

    public byte[] BuildReturnWorkbook(
        PurchaseReturnDetailResult purchaseReturn,
        IStringLocalizer<SharedResource> localizer,
        bool rightToLeft)
    {
        ArgumentNullException.ThrowIfNull(purchaseReturn);
        ArgumentNullException.ThrowIfNull(localizer);

        var summaryRows = new List<ExcelRow>
        {
            ExcelRow.Header(localizer["Purchasing_Field"].Value, localizer["Purchasing_Value"].Value),
            ExcelRow.KeyValue(localizer["Purchasing_ReturnNumber"].Value, purchaseReturn.ReturnNumber),
            ExcelRow.KeyValue(localizer["Purchasing_SystemInvoiceNumber"].Value, purchaseReturn.InvoiceNumber),
            ExcelRow.KeyValue(localizer["Purchasing_Supplier"].Value, purchaseReturn.SupplierName),
            ExcelRow.KeyValue(localizer["Inventory_Warehouse"].Value, FormatWarehouse(purchaseReturn.WarehouseName, purchaseReturn.WarehouseCode)),
            ExcelRow.KeyValue(localizer["Purchasing_ReturnDate"].Value, purchaseReturn.ReturnDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ExcelRow.KeyValue(localizer["Purchasing_Status"].Value, localizer[$"Purchasing_Status_{purchaseReturn.Status}"].Value),
            ExcelRow.KeyMoney(localizer["Purchasing_GrossReturnAmount"].Value, purchaseReturn.GrossTotalReturnAmount),
            ExcelRow.KeyMoney(localizer["Purchasing_ProratedDiscount"].Value, purchaseReturn.TotalProratedDiscountAmount),
            ExcelRow.KeyMoney(localizer["Purchasing_NetReturnAmount"].Value, purchaseReturn.TotalReturnAmount, bold: true),
            ExcelRow.KeyValue(localizer["Purchasing_ReturnReason"].Value, purchaseReturn.Reason),
            ExcelRow.KeyValue(localizer["Purchasing_Notes"].Value, purchaseReturn.Notes ?? "-")
        };

        var lineRows = new List<ExcelRow>
        {
            ExcelRow.Header(
                localizer["Catalog_Sku"].Value,
                localizer["Catalog_Product"].Value,
                localizer["Purchasing_Unit"].Value,
                localizer["Purchasing_ReturnQuantity"].Value,
                localizer["Purchasing_UnitPurchasePrice"].Value,
                localizer["Purchasing_GrossReturnAmount"].Value,
                localizer["Purchasing_ProratedDiscount"].Value,
                localizer["Purchasing_NetReturnAmount"].Value,
                localizer["Purchasing_Notes"].Value)
        };

        foreach (var line in purchaseReturn.Lines)
        {
            lineRows.Add(new ExcelRow([
                ExcelCell.Text(line.SkuSnapshot),
                ExcelCell.Text(line.ProductName),
                ExcelCell.Text(line.UnitNameSnapshot ?? "-"),
                ExcelCell.Qty(line.ReturnQuantity),
                ExcelCell.Money(line.UnitPurchasePrice),
                ExcelCell.Money(line.GrossReturnAmount),
                ExcelCell.Money(line.ProratedDiscountAmount),
                ExcelCell.Money(line.ReturnAmount),
                ExcelCell.Text(line.Notes ?? "-")
            ]));
        }

        return BuildWorkbook([
            new ExcelSheet(localizer["Purchasing_ReturnDetails"].Value, summaryRows, [30, 38], rightToLeft),
            new ExcelSheet(localizer["Purchasing_ReturnLines"].Value, lineRows, [18, 30, 14, 14, 16, 16, 16, 16, 26], rightToLeft)
        ]);
    }

    public byte[] BuildPaymentReceiptWorkbook(
        SupplierPaymentResult payment,
        IStringLocalizer<SharedResource> localizer,
        bool rightToLeft)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(localizer);

        var rows = new List<ExcelRow>
        {
            ExcelRow.Header(localizer["Purchasing_Field"].Value, localizer["Purchasing_Value"].Value),
            ExcelRow.KeyValue(localizer["Purchasing_PaymentNumber"].Value, payment.PaymentNumber),
            ExcelRow.KeyValue(localizer["Purchasing_SystemInvoiceNumber"].Value, payment.InvoiceNumber),
            ExcelRow.KeyValue(localizer["Purchasing_Supplier"].Value, payment.SupplierName),
            ExcelRow.KeyValue(localizer["Purchasing_PaymentDate"].Value, payment.PaymentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ExcelRow.KeyValue(localizer["Purchasing_PaymentMethod"].Value, localizer[$"Purchasing_PaymentMethod_{payment.PaymentMethod}"].Value),
            ExcelRow.KeyMoney(localizer["Purchasing_PaymentAmount"].Value, payment.Amount, bold: true),
            ExcelRow.KeyValue(localizer["Purchasing_Currency"].Value, payment.Currency),
            ExcelRow.KeyValue(localizer["Purchasing_Status"].Value, localizer[$"Purchasing_PaymentStatus_{payment.Status}"].Value),
            ExcelRow.KeyValue(localizer["Purchasing_ReferenceNumber"].Value, payment.ReferenceNumber ?? "-"),
            ExcelRow.KeyValue(localizer["Purchasing_Notes"].Value, payment.Notes ?? "-")
        };

        if (payment.Status == SupplierPaymentStatus.Voided)
        {
            rows.Add(ExcelRow.KeyValue(localizer["Purchasing_VoidReason"].Value, payment.VoidReason ?? "-"));
        }

        return BuildWorkbook([
            new ExcelSheet(localizer["Purchasing_PaymentReceiptTitle"].Value, rows, [28, 38], rightToLeft)
        ]);
    }

    public byte[] BuildSupplierStatementWorkbook(
        SupplierStatementResult statement,
        IStringLocalizer<SharedResource> localizer,
        bool rightToLeft)
    {
        ArgumentNullException.ThrowIfNull(statement);
        ArgumentNullException.ThrowIfNull(localizer);

        var periodText = (statement.FromDate, statement.ToDate) switch
        {
            (DateOnly f, DateOnly t) => $"{f:yyyy-MM-dd} → {t:yyyy-MM-dd}",
            (DateOnly f, null) => $"{f:yyyy-MM-dd} → —",
            (null, DateOnly t) => $"— → {t:yyyy-MM-dd}",
            _ => localizer["Common_All"].Value
        };

        var statementRows = new List<ExcelRow>
        {
            ExcelRow.Section(localizer["Purchasing_SupplierStatementTitle"].Value + " — " + statement.SupplierName),
            ExcelRow.KeyValue(localizer["Purchasing_StatementPeriod"].Value, periodText),
            ExcelRow.KeyMoney(localizer["Purchasing_OpeningBalance"].Value, statement.OpeningBalance, bold: true),
            ExcelRow.KeyMoney(localizer["Purchasing_PeriodCredit"].Value, statement.TotalPeriodCredit),
            ExcelRow.KeyMoney(localizer["Purchasing_PeriodDebit"].Value, statement.TotalPeriodDebit),
            ExcelRow.KeyMoney(localizer["Purchasing_ClosingBalance"].Value, statement.ClosingBalance, bold: true),
            ExcelRow.KeyMoney(localizer["Purchasing_UnpaidPayableBalance"].Value, statement.UnpaidPayableBalance),
            ExcelRow.KeyMoney(localizer["Purchasing_SupplierCreditBalance"].Value, statement.SupplierCreditBalance),
            ExcelRow.KeyMoney(localizer["Purchasing_NetBalance"].Value, statement.NetBalance, bold: true),
            ExcelRow.Empty(),
            ExcelRow.Header(
                localizer["Purchasing_Date"].Value,
                localizer["Purchasing_DocumentNumber"].Value,
                localizer["Purchasing_TransactionType"].Value,
                localizer["Purchasing_Status"].Value,
                localizer["Purchasing_Debit"].Value,
                localizer["Purchasing_Credit"].Value,
                localizer["Purchasing_RunningBalance"].Value,
                localizer["Purchasing_Notes"].Value)
        };

        foreach (var row in statement.Rows)
        {
            var note = row.Notes;
            if (row.EntryType == SupplierStatementEntryType.CreditSettlement && row.ReferenceAmount.HasValue)
            {
                var settledNote = string.Format(
                    CultureInfo.InvariantCulture,
                    localizer["Purchasing_StatementSettlementNote"].Value,
                    row.ReferenceAmount.Value.ToString("F2", CultureInfo.InvariantCulture));
                note = string.IsNullOrWhiteSpace(note) ? settledNote : $"{settledNote} — {note}";
            }

            statementRows.Add(new ExcelRow([
                ExcelCell.Text(row.TransactionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ExcelCell.Text(row.DocumentNumber),
                ExcelCell.Text(localizer[$"Purchasing_StatementEntry_{row.EntryType}"].Value),
                ExcelCell.Text(localizer[$"Purchasing_StatementStatus_{row.StatusLabel}"].Value),
                row.Debit > 0m ? ExcelCell.Money(row.Debit) : ExcelCell.Text("-"),
                row.Credit > 0m ? ExcelCell.Money(row.Credit) : ExcelCell.Text("-"),
                ExcelCell.Money(row.RunningBalance),
                ExcelCell.Text(note ?? "-")
            ]));
        }

        var creditRows = new List<ExcelRow>
        {
            ExcelRow.Header(
                localizer["Purchasing_Date"].Value,
                localizer["Purchasing_CreditEntryType"].Value,
                localizer["Purchasing_CreditDirection"].Value,
                localizer["Purchasing_Amount"].Value,
                localizer["Purchasing_Notes"].Value)
        };

        foreach (var entry in statement.CreditEntries)
        {
            var localizedNote = SupplierCreditNoteLocalizer.Localize(localizer, entry.Notes, rightToLeft);
            var signedAmount = entry.Direction == SupplierCreditDirection.Credit ? entry.Amount : -entry.Amount;
            creditRows.Add(new ExcelRow([
                ExcelCell.Text(entry.OccurredAtUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                ExcelCell.Text(localizer[$"Purchasing_CreditEntryType_{entry.EntryType}"].Value),
                ExcelCell.Text(localizer[$"Purchasing_CreditDirection_{entry.Direction}"].Value),
                ExcelCell.Money(signedAmount),
                ExcelCell.Text(localizedNote)
            ]));
        }

        return BuildWorkbook([
            new ExcelSheet(localizer["Purchasing_SupplierStatementTitle"].Value, statementRows, [14, 22, 20, 14, 15, 15, 16, 36], rightToLeft),
            new ExcelSheet(localizer["Purchasing_SupplierCreditLedgerTitle"].Value, creditRows, [18, 26, 14, 16, 40], rightToLeft)
        ]);
    }

    private static string FormatWarehouse(string? name, string? code)
    {
        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(code))
        {
            return "-";
        }

        return string.IsNullOrWhiteSpace(code) ? name! : $"{name} ({code})";
    }

    private static byte[] BuildWorkbook(IReadOnlyList<ExcelSheet> sheets)
    {
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sanitizedSheets = new List<(string Name, ExcelSheet Sheet)>(sheets.Count);
        for (var i = 0; i < sheets.Count; i++)
        {
            sanitizedSheets.Add((SanitizeSheetName(sheets[i].Name, i + 1, usedNames), sheets[i]));
        }

        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteZipEntry(archive, "[Content_Types].xml", BuildContentTypesXml(sanitizedSheets.Count));
            WriteZipEntry(archive, "_rels/.rels", BuildRootRelsXml());
            WriteZipEntry(archive, "xl/workbook.xml", BuildWorkbookXml(sanitizedSheets.Select(s => s.Name).ToList()));
            WriteZipEntry(archive, "xl/_rels/workbook.xml.rels", BuildWorkbookRelsXml(sanitizedSheets.Count));
            WriteZipEntry(archive, "xl/styles.xml", BuildStylesXml());

            for (var i = 0; i < sanitizedSheets.Count; i++)
            {
                var sheet = sanitizedSheets[i].Sheet;
                WriteZipEntry(archive, $"xl/worksheets/sheet{i + 1}.xml", BuildWorksheetXml(sheet));
            }
        }

        return memory.ToArray();
    }

    private static string SanitizeSheetName(string rawName, int index, HashSet<string> usedNames)
    {
        var invalid = new[] { '\\', '/', '*', '?', ':', '[', ']' };
        var cleaned = new string((rawName ?? string.Empty).Where(ch => !invalid.Contains(ch) && !char.IsControl(ch)).ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            cleaned = $"Sheet{index}";
        }

        if (cleaned.Length > 31)
        {
            cleaned = cleaned[..31];
        }

        var candidate = cleaned;
        var suffix = 2;
        while (!usedNames.Add(candidate))
        {
            var tag = $" {suffix++}";
            var maxBase = 31 - tag.Length;
            candidate = (cleaned.Length > maxBase ? cleaned[..maxBase] : cleaned) + tag;
        }

        return candidate;
    }

    private static void WriteZipEntry(ZipArchive archive, string entryPath, string xmlContent)
    {
        var entry = archive.CreateEntry(entryPath, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(xmlContent);
    }

    private static string BuildContentTypesXml(int sheetCount)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        sb.Append("""<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        sb.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        sb.Append("""<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
        for (var i = 1; i <= sheetCount; i++)
        {
            sb.Append($"""<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        }
        sb.Append("""<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
        sb.Append("</Types>");
        return sb.ToString();
    }

    private static string BuildRootRelsXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
        </Relationships>
        """;

    private static string BuildWorkbookXml(IReadOnlyList<string> sheetNames)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>""");
        for (var i = 0; i < sheetNames.Count; i++)
        {
            var id = i + 1;
            sb.Append($"""<sheet name="{XmlEscape(sheetNames[i])}" sheetId="{id}" r:id="rId{id}"/>""");
        }
        sb.Append("</sheets></workbook>");
        return sb.ToString();
    }

    private static string BuildWorkbookRelsXml(int sheetCount)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        for (var i = 1; i <= sheetCount; i++)
        {
            sb.Append($"""<Relationship Id="rId{i}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{i}.xml"/>""");
        }
        sb.Append($"""<Relationship Id="rId{sheetCount + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");
        sb.Append("</Relationships>");
        return sb.ToString();
    }

    private static string BuildStylesXml() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <numFmts count="1">
            <numFmt numFmtId="164" formatCode="0.###"/>
          </numFmts>
          <fonts count="4">
            <font><sz val="11"/><name val="Calibri"/></font>
            <font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font>
            <font><b/><sz val="11"/><color rgb="FF1F4E79"/><name val="Calibri"/></font>
            <font><b/><sz val="11"/><color rgb="FF000000"/><name val="Calibri"/></font>
          </fonts>
          <fills count="4">
            <fill><patternFill patternType="none"/></fill>
            <fill><patternFill patternType="gray125"/></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FF1F4E79"/></patternFill></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FFD9E2F3"/></patternFill></fill>
          </fills>
          <borders count="1">
            <border><left/><right/><top/><bottom/><diagonal/></border>
          </borders>
          <cellStyleXfs count="1">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0"/>
          </cellStyleXfs>
          <cellXfs count="7">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
            <xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/>
            <xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="0" fontId="2" fillId="3" borderId="0" xfId="0" applyFont="1" applyFill="1"/>
            <xf numFmtId="0" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1"/>
            <xf numFmtId="4" fontId="3" fillId="0" borderId="0" xfId="0" applyFont="1" applyNumberFormat="1"/>
          </cellXfs>
        </styleSheet>
        """;

    private static string BuildWorksheetXml(ExcelSheet sheet)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        sb.Append($"<sheetViews><sheetView workbookViewId=\"0\" rightToLeft=\"{(sheet.RightToLeft ? "1" : "0")}\"/></sheetViews>");

        sb.Append("<cols>");
        for (var i = 0; i < sheet.ColumnWidths.Count; i++)
        {
            var colNum = i + 1;
            sb.Append($"<col min=\"{colNum}\" max=\"{colNum}\" width=\"{sheet.ColumnWidths[i].ToString(CultureInfo.InvariantCulture)}\" customWidth=\"1\"/>");
        }
        sb.Append("</cols>");

        sb.Append("<sheetData>");
        for (var r = 0; r < sheet.Rows.Count; r++)
        {
            var rowNumber = r + 1;
            var row = sheet.Rows[r];
            sb.Append($"<row r=\"{rowNumber}\">");
            for (var c = 0; c < row.Cells.Count; c++)
            {
                var cell = row.Cells[c];
                var cellRef = $"{GetColumnName(c)}{rowNumber}";
                var styleAttr = cell.StyleId > 0 ? $" s=\"{cell.StyleId}\"" : string.Empty;

                if (cell.NumericValue.HasValue)
                {
                    var num = cell.NumericValue.Value.ToString(CultureInfo.InvariantCulture);
                    sb.Append($"<c r=\"{cellRef}\"{styleAttr}><v>{num}</v></c>");
                }
                else
                {
                    sb.Append($"<c r=\"{cellRef}\" t=\"inlineStr\"{styleAttr}><is><t xml:space=\"preserve\">{XmlEscape(cell.TextValue)}</t></is></c>");
                }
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

    private static string XmlEscape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        // Filter out illegal XML 1.0 control characters.
        var filtered = new string(value.Where(c => c is '\t' or '\n' or '\r' || c >= 0x20).ToArray());
        return new XText(filtered).ToString();
    }

    private sealed record ExcelSheet(
        string Name,
        IReadOnlyList<ExcelRow> Rows,
        IReadOnlyList<double> ColumnWidths,
        bool RightToLeft);

    private sealed record ExcelRow(IReadOnlyList<ExcelCell> Cells)
    {
        public static ExcelRow Empty() => new([]);

        public static ExcelRow Header(params string[] values) =>
            new(values.Select(v => ExcelCell.Text(v, StyleHeader)).ToList());

        public static ExcelRow Section(string title) =>
            new([ExcelCell.Text(title, StyleSectionTitle)]);

        public static ExcelRow KeyValue(string key, string value, bool bold = false) =>
            new([ExcelCell.Text(key, bold ? StyleLabelBold : StyleDefault), ExcelCell.Text(value, bold ? StyleLabelBold : StyleDefault)]);

        public static ExcelRow KeyMoney(string key, decimal amount, bool bold = false) =>
            new([ExcelCell.Text(key, bold ? StyleLabelBold : StyleDefault), ExcelCell.Money(amount, bold ? StyleMoneyBold : StyleMoney)]);
    }

    private sealed record ExcelCell(string? TextValue, decimal? NumericValue, int StyleId)
    {
        public static ExcelCell Text(string value, int styleId = StyleDefault) => new(value, null, styleId);
        public static ExcelCell Money(decimal value, int styleId = StyleMoney) => new(null, value, styleId);
        public static ExcelCell Qty(decimal value, int styleId = StyleQty) => new(null, value, styleId);
    }
}
