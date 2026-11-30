using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace TAPortal.Web.Services.TaxInvoices;

// One goods/service line of an invoice XML (TT78 layout: HDon/DLHDon/NDHDon/DSHHDVu/HHDVu).
public sealed record TaxInvoiceLine(string? LineNo, string? Name, string? Unit, decimal? Quantity, decimal? UnitPrice, decimal? Discount, decimal? Amount, string? VatRate);

public static class TaxInvoiceXml
{
    // Reads the goods lines of an invoice XML; an unreadable file gives no lines (the summary sheet still lists the invoice).
    // DTDs and external entities are refused.
    public static IReadOnlyList<TaxInvoiceLine> Lines(byte[] xml)
    {
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 20_000_000 });
            var doc = XDocument.Load(reader);
            return doc.Descendants().Where(e => e.Name.LocalName == "HHDVu").Select(e => new TaxInvoiceLine(
                Text(e, "STT"), Text(e, "THHDVu"), Text(e, "DVTinh"), Number(e, "SLuong"), Number(e, "DGia"), Number(e, "STCKhau"), Number(e, "ThTien"), Text(e, "TSuat"))).ToList();
        }
        catch (Exception ex) when (ex is XmlException or SecurityException or InvalidOperationException)
        {
            return [];
        }
    }

    private static string? Text(XElement e, string name) => e.Elements().FirstOrDefault(x => x.Name.LocalName == name)?.Value.Trim() is { Length: > 0 } s ? s : null;

    private static decimal? Number(XElement e, string name) =>
        decimal.TryParse(Text(e, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
}

// Excel workbook for accountants: "Mua vào" and "Bán ra" summaries (amounts as numbers) and "Chi tiết hàng hóa" read from
// the stored XML files. Written without a third-party package; text never becomes a formula (inline strings only).
public static class TaxInvoiceExcel
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private abstract record Cell;
    private sealed record TextCell(string? Value) : Cell;
    private sealed record NumberCell(decimal? Value) : Cell;
    private sealed record Sheet(string Name, IReadOnlyList<string> Headers, IReadOnlyList<double> Widths, IEnumerable<IReadOnlyList<Cell>> Rows);

    public static byte[] Build(IReadOnlyList<TaxInvoiceRow> rows, IReadOnlyList<(TaxInvoiceRow Row, byte[] Xml)> xmlFiles, string? customerTaxCode)
    {
        var summaryHeaders = new[] { "STT", "Ngày lập", "Ký hiệu mẫu số", "Ký hiệu hóa đơn", "Số hóa đơn", "MST đối tác", "Tên đối tác", "Tiền chưa thuế", "Tiền thuế", "Tổng tiền thanh toán", "Tiền tệ", "Loại hóa đơn", "Trạng thái", "Xử lý của CQT", "Kiểm tra", "Có XML" };
        var summaryWidths = new double[] { 6, 12, 10, 14, 12, 16, 40, 16, 14, 18, 8, 16, 18, 26, 36, 8 };
        IEnumerable<IReadOnlyList<Cell>> Summary(string direction) => rows.Where(r => r.Direction == direction).OrderBy(r => r.InvoiceDate).ThenBy(r => r.Series).ThenBy(r => r.Number, NumberOrder)
            .Select((r, i) =>
            {
                var purchase = direction == TaxInvoiceDirections.Purchase;
                var problems = TaxInvoiceCheck.Problems(r, customerTaxCode);
                return (IReadOnlyList<Cell>)new Cell[]
                {
                    new NumberCell(i + 1), new TextCell(r.InvoiceDate.ToString("dd/MM/yyyy")), new TextCell(r.TemplateCode), new TextCell(r.Series), new TextCell(r.Number),
                    new TextCell(purchase ? r.SellerTaxCode : r.BuyerTaxCode), new TextCell(purchase ? r.SellerName : r.BuyerName),
                    new NumberCell(r.AmountBeforeTax), new NumberCell(r.TaxAmount), new NumberCell(r.TotalAmount), new TextCell(r.Currency ?? "VND"),
                    new TextCell(r.CashRegister ? "Máy tính tiền" : "Hóa đơn điện tử"), new TextCell(TaxInvoiceCheck.StatusLabel(r.Status)),
                    new TextCell(TaxInvoiceCheck.ProcessLabel(r.ProcessStatus)), new TextCell(problems.Count == 0 ? "Hợp lệ" : string.Join("; ", problems)), new TextCell(r.HasXml ? "Có" : "Chưa")
                };
            });
        var detailHeaders = new[] { "Loại", "Ngày lập", "Ký hiệu", "Số hóa đơn", "MST đối tác", "Tên đối tác", "STT dòng", "Tên hàng hóa, dịch vụ", "Đơn vị tính", "Số lượng", "Đơn giá", "Chiết khấu", "Thành tiền", "Thuế suất" };
        var detailWidths = new double[] { 10, 12, 14, 12, 16, 36, 8, 48, 10, 12, 14, 12, 16, 10 };
        IEnumerable<IReadOnlyList<Cell>> Details() => xmlFiles.OrderBy(f => f.Row.Direction).ThenBy(f => f.Row.InvoiceDate).ThenBy(f => f.Row.Number, NumberOrder)
            .SelectMany(f =>
            {
                var r = f.Row;
                var purchase = r.Direction == TaxInvoiceDirections.Purchase;
                return TaxInvoiceXml.Lines(f.Xml).Select(l => (IReadOnlyList<Cell>)new Cell[]
                {
                    new TextCell(TaxInvoiceDirections.Label(r.Direction)), new TextCell(r.InvoiceDate.ToString("dd/MM/yyyy")), new TextCell(r.Symbol), new TextCell(r.Number),
                    new TextCell(purchase ? r.SellerTaxCode : r.BuyerTaxCode), new TextCell(purchase ? r.SellerName : r.BuyerName), new TextCell(l.LineNo), new TextCell(l.Name),
                    new TextCell(l.Unit), new NumberCell(l.Quantity), new NumberCell(l.UnitPrice), new NumberCell(l.Discount), new NumberCell(l.Amount), new TextCell(l.VatRate)
                });
            });
        return Write([
            new("Mua vào", summaryHeaders, summaryWidths, Summary(TaxInvoiceDirections.Purchase)),
            new("Bán ra", summaryHeaders, summaryWidths, Summary(TaxInvoiceDirections.Sold)),
            new("Chi tiết hàng hóa", detailHeaders, detailWidths, Details())
        ]);
    }

    // Invoice numbers sort as numbers when they are numbers ("9" before "10").
    private static readonly IComparer<string> NumberOrder = Comparer<string>.Create((a, b) =>
        long.TryParse(a, out var x) && long.TryParse(b, out var y) ? x.CompareTo(y) : string.CompareOrdinal(a, b));

    private static byte[] Write(IReadOnlyList<Sheet> sheets)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var overrides = string.Concat(sheets.Select((_, i) => $"<Override PartName=\"/xl/worksheets/sheet{i + 1}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>"));
            Part(zip, "[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" + overrides + "</Types>");
            Part(zip, "_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            var rels = string.Concat(sheets.Select((_, i) => $"<Relationship Id=\"rId{i + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i + 1}.xml\"/>"));
            Part(zip, "xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + rels
                + $"<Relationship Id=\"rId{sheets.Count + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
            var names = string.Concat(sheets.Select((s, i) => $"<sheet name=\"{Esc(s.Name)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>"));
            Part(zip, "xl/workbook.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>" + names + "</sheets></workbook>");
            // Styles: 0 default, 1 bold header on light gold, 2 number #,##0.## .
            Part(zip, "xl/styles.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"#,##0.##\"/></numFmts><fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts><fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFFF3C4\"/></patternFill></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"3\"><xf/><xf fontId=\"1\" fillId=\"2\" applyFont=\"1\" applyFill=\"1\"/><xf numFmtId=\"164\" applyNumberFormat=\"1\"/></cellXfs></styleSheet>");
            for (var i = 0; i < sheets.Count; i++) WriteSheet(zip, $"xl/worksheets/sheet{i + 1}.xml", sheets[i]);
        }
        return ms.ToArray();
    }

    private static void WriteSheet(ZipArchive zip, string path, Sheet sheet)
    {
        using var w = new StreamWriter(zip.CreateEntry(path, CompressionLevel.Fastest).Open(), new UTF8Encoding(false));
        w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
        w.Write("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews><cols>");
        for (var c = 0; c < sheet.Widths.Count; c++) w.Write($"<col min=\"{c + 1}\" max=\"{c + 1}\" width=\"{sheet.Widths[c].ToString(CultureInfo.InvariantCulture)}\" customWidth=\"1\"/>");
        w.Write("</cols><sheetData><row r=\"1\">");
        for (var c = 0; c < sheet.Headers.Count; c++) w.Write($"<c r=\"{Column(c)}1\" s=\"1\" t=\"inlineStr\"><is><t>{Esc(sheet.Headers[c])}</t></is></c>");
        w.Write("</row>");
        var r = 1;
        foreach (var row in sheet.Rows)
        {
            r++;
            w.Write($"<row r=\"{r}\">");
            for (var c = 0; c < row.Count; c++)
            {
                switch (row[c])
                {
                    case NumberCell { Value: { } n }: w.Write($"<c r=\"{Column(c)}{r}\" s=\"2\"><v>{n.ToString(CultureInfo.InvariantCulture)}</v></c>"); break;
                    case TextCell { Value: { Length: > 0 } t }: w.Write($"<c r=\"{Column(c)}{r}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Esc(t)}</t></is></c>"); break;
                }
            }
            w.Write("</row>");
        }
        w.Write("</sheetData>");
        w.Write($"<autoFilter ref=\"A1:{Column(sheet.Headers.Count - 1)}{Math.Max(r, 1)}\"/>");
        w.Write("</worksheet>");
    }

    private static void Part(ZipArchive zip, string path, string content)
    {
        using var w = new StreamWriter(zip.CreateEntry(path, CompressionLevel.Fastest).Open(), new UTF8Encoding(false));
        w.Write(content);
    }

    private static string Column(int index)
    {
        var name = "";
        for (index++; index > 0; index = (index - 1) / 26) name = (char)('A' + (index - 1) % 26) + name;
        return name;
    }

    // XML escape and drop characters XML 1.0 cannot hold.
    private static string Esc(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (ch < 0x20 && ch is not ('\t' or '\n' or '\r')) continue;
            sb.Append(ch switch { '&' => "&amp;", '<' => "&lt;", '>' => "&gt;", '"' => "&quot;", _ => ch.ToString() });
        }
        return sb.ToString();
    }
}
