using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace TACustomerPortal.Web.Services;

/// <summary>
/// SERVICE-PACKAGES phase 7: reads an uploaded payment request form (Word .docx or Excel .xlsx) into simple HTML (paragraphs,
/// bold/italic, alignment, tables, pictures as data: URIs) so it can be shown, analysed and turned into a template. PDF files
/// go to the analysis as they are. Zip bombs and oversized parts are refused.
/// </summary>
public static class PaymentRequestFiles
{
    private const long MaxPartBytes = 20 * 1024 * 1024;
    private const int MaxPictureBytes = 400 * 1024;
    private const int MaxPictures = 6;

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public sealed class FileException(string message) : Exception(message);

    /// <summary>HTML of a .docx or .xlsx; null for a PDF (sent to the analysis as a document).</summary>
    public static string? ToHtml(string extension, byte[] data)
    {
        try
        {
            return extension.ToLowerInvariant() switch
            {
                ".docx" => Docx(data),
                ".xlsx" => Xlsx(data),
                ".pdf" => IsPdf(data) ? null : throw new FileException("File PDF không đọc được."),
                _ => throw new FileException("Chỉ nhận file Word (.docx), Excel (.xlsx) hoặc PDF.")
            };
        }
        catch (FileException) { throw; }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException or IOException or KeyNotFoundException or NullReferenceException)
        {
            throw new FileException("File không đọc được. Hãy lưu lại bằng Word/Excel (định dạng .docx/.xlsx) rồi tải lên.");
        }
    }

    public static bool IsPdf(byte[] data) => data.Length > 5 && data[0] == '%' && data[1] == 'P' && data[2] == 'D' && data[3] == 'F';

    private static XDocument? Part(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path);
        if (entry is null) return null;
        if (entry.Length > MaxPartBytes) throw new FileException("File quá lớn hoặc không hợp lệ.");
        using var s = entry.Open();
        return XDocument.Load(s);
    }

    private static byte[]? Bytes(ZipArchive zip, string path, int max)
    {
        var entry = zip.GetEntry(path);
        if (entry is null || entry.Length > max) return null;
        using var s = entry.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static Dictionary<string, string> Relationships(ZipArchive zip, string path) =>
        Part(zip, path)?.Root?.Elements(Rel + "Relationship").Where(e => e.Attribute("Id") is not null && e.Attribute("Target") is not null)
            .ToDictionary(e => e.Attribute("Id")!.Value, e => e.Attribute("Target")!.Value) ?? [];

    private static string E(string s) => WebUtility.HtmlEncode(s);

    // ---------- Word ----------

    private static string Docx(byte[] data)
    {
        using var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
        var doc = Part(zip, "word/document.xml") ?? throw new FileException("Không thấy nội dung văn bản trong file Word.");
        var rels = Relationships(zip, "word/_rels/document.xml.rels");
        var ctx = new DocxContext(zip, rels);
        var sb = new StringBuilder("<div style=\"font-family:'Times New Roman',Times,serif;font-size:14px;line-height:1.45\">");
        // The first header (letterhead, logo) usually belongs on the form.
        var headerRel = doc.Descendants(W + "headerReference").Select(h => h.Attribute(R + "id")?.Value).FirstOrDefault(id => id is not null && rels.ContainsKey(id));
        if (headerRel is not null && Part(zip, "word/" + rels[headerRel].TrimStart('/')) is { Root: { } header })
        {
            var hrels = Relationships(zip, "word/_rels/" + Path.GetFileName(rels[headerRel]) + ".rels");
            var hctx = new DocxContext(zip, hrels) { Pictures = ctx.Pictures };
            foreach (var block in header.Elements()) Block(block, hctx, sb);
            ctx.Pictures = hctx.Pictures;
        }
        var body = doc.Root?.Element(W + "body") ?? throw new FileException("File Word không có nội dung.");
        foreach (var block in body.Elements()) Block(block, ctx, sb);
        return sb.Append("</div>").ToString();
    }

    private sealed class DocxContext(ZipArchive zip, Dictionary<string, string> rels)
    {
        public ZipArchive Zip { get; } = zip;
        public Dictionary<string, string> Rels { get; } = rels;
        public int Pictures { get; set; }
    }

    private static void Block(XElement e, DocxContext ctx, StringBuilder sb)
    {
        if (e.Name == W + "p") Paragraph(e, ctx, sb);
        else if (e.Name == W + "tbl") Table(e, ctx, sb);
        else if (e.Name == W + "sdt") foreach (var c in e.Element(W + "sdtContent")?.Elements() ?? []) Block(c, ctx, sb);
    }

    private static void Paragraph(XElement p, DocxContext ctx, StringBuilder sb)
    {
        var jc = p.Element(W + "pPr")?.Element(W + "jc")?.Attribute(W + "val")?.Value;
        var align = jc switch { "center" => "center", "right" or "end" => "right", "both" => "justify", _ => null };
        var inner = new StringBuilder();
        foreach (var run in p.Descendants().Where(d => d.Name == W + "r")) Run(run, ctx, inner);
        sb.Append(align is null ? "<p style=\"margin:0 0 4px\">" : $"<p style=\"margin:0 0 4px;text-align:{align}\">");
        sb.Append(inner.Length == 0 ? "&nbsp;" : inner.ToString()).Append("</p>");
    }

    private static void Run(XElement run, DocxContext ctx, StringBuilder sb)
    {
        var pr = run.Element(W + "rPr");
        bool On(string name) => pr?.Element(W + name) is { } x && x.Attribute(W + "val")?.Value is not ("0" or "false");
        var bold = On("b");
        var italic = On("i");
        var underline = pr?.Element(W + "u") is { } u && u.Attribute(W + "val")?.Value != "none";
        var size = pr?.Element(W + "sz")?.Attribute(W + "val")?.Value is { } sz && int.TryParse(sz, out var half) && half is >= 12 and <= 96 ? half / 2.0 : (double?)null;
        var text = new StringBuilder();
        foreach (var c in run.Elements())
        {
            if (c.Name == W + "t") text.Append(E(c.Value));
            else if (c.Name == W + "tab") text.Append("&emsp;");
            else if (c.Name == W + "br" || c.Name == W + "cr") text.Append("<br>");
            else if (c.Name == W + "drawing" || c.Name == W + "pict") text.Append(Picture(c, ctx));
        }
        if (text.Length == 0) return;
        var style = new List<string>();
        if (bold) style.Add("font-weight:bold");
        if (italic) style.Add("font-style:italic");
        if (underline) style.Add("text-decoration:underline");
        if (size is { } pt && Math.Abs(pt - 13) > 0.6) style.Add($"font-size:{pt.ToString(System.Globalization.CultureInfo.InvariantCulture)}pt");
        if (style.Count == 0) sb.Append(text);
        else sb.Append("<span style=\"").Append(string.Join(';', style)).Append("\">").Append(text).Append("</span>");
    }

    private static string Picture(XElement drawing, DocxContext ctx)
    {
        var id = drawing.Descendants(A + "blip").Select(b => b.Attribute(R + "embed")?.Value).FirstOrDefault(v => v is not null)
                 ?? drawing.Descendants().Select(d => d.Attribute(R + "id")?.Value).FirstOrDefault(v => v is not null);
        if (id is null || !ctx.Rels.TryGetValue(id, out var target) || ctx.Pictures >= MaxPictures) return "";
        var path = target.StartsWith('/') ? target.TrimStart('/') : "word/" + target;
        var type = Path.GetExtension(path).ToLowerInvariant() switch { ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", _ => null };
        if (type is null || Bytes(ctx.Zip, path, MaxPictureBytes) is not { } bytes) return "";
        ctx.Pictures++;
        return $"<img src=\"data:{type};base64,{Convert.ToBase64String(bytes)}\" alt=\"\" style=\"max-width:180px;max-height:120px\">";
    }

    private static void Table(XElement tbl, DocxContext ctx, StringBuilder sb)
    {
        var bordered = tbl.Element(W + "tblPr")?.Element(W + "tblBorders")?.Elements().Any(b => b.Attribute(W + "val")?.Value is not ("nil" or "none")) == true;
        var cell = bordered ? "border:1px solid #444;padding:4px 6px;vertical-align:top" : "padding:2px 6px;vertical-align:top";
        sb.Append("<table style=\"width:100%;border-collapse:collapse;margin:4px 0\">");
        foreach (var tr in tbl.Elements(W + "tr"))
        {
            sb.Append("<tr>");
            foreach (var tc in tr.Elements(W + "tc"))
            {
                var span = tc.Element(W + "tcPr")?.Element(W + "gridSpan")?.Attribute(W + "val")?.Value;
                if (tc.Element(W + "tcPr")?.Element(W + "vMerge") is { } vm && vm.Attribute(W + "val")?.Value != "restart") { sb.Append($"<td style=\"{cell}\"></td>"); continue; }
                sb.Append(span is not null && int.TryParse(span, out var n) && n > 1 ? $"<td colspan=\"{n}\" style=\"{cell}\">" : $"<td style=\"{cell}\">");
                foreach (var block in tc.Elements()) Block(block, ctx, sb);
                sb.Append("</td>");
            }
            sb.Append("</tr>");
        }
        sb.Append("</table>");
    }

    // ---------- Excel ----------

    private static string Xlsx(byte[] data)
    {
        using var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
        var shared = Part(zip, "xl/sharedStrings.xml")?.Root?.Elements(S + "si").Select(si => string.Concat(si.Descendants(S + "t").Select(t => t.Value))).ToList() ?? [];
        var workbook = Part(zip, "xl/workbook.xml") ?? throw new FileException("Không thấy bảng tính trong file Excel.");
        var rels = Relationships(zip, "xl/_rels/workbook.xml.rels");
        var first = workbook.Descendants(S + "sheet").FirstOrDefault() ?? throw new FileException("File Excel không có trang tính.");
        var relId = first.Attribute(R + "id")?.Value;
        var target = relId is not null && rels.TryGetValue(relId, out var t) ? t : "worksheets/sheet1.xml";
        var sheet = Part(zip, target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target) ?? throw new FileException("Không đọc được trang tính đầu tiên.");
        var rows = sheet.Descendants(S + "row").Take(200).ToList();
        var grid = new SortedDictionary<int, SortedDictionary<int, string>>();
        var maxCol = 0;
        foreach (var row in rows)
        {
            var r = int.TryParse(row.Attribute("r")?.Value, out var rn) ? rn : grid.Count + 1;
            var cells = new SortedDictionary<int, string>();
            foreach (var c in row.Elements(S + "c"))
            {
                var col = Column(c.Attribute("r")?.Value) ?? cells.Count + 1;
                if (col > 40) continue;
                var type = c.Attribute("t")?.Value;
                var raw = c.Element(S + "v")?.Value;
                var value = type switch
                {
                    "s" when int.TryParse(raw, out var i) && i >= 0 && i < shared.Count => shared[i],
                    "inlineStr" => string.Concat(c.Descendants(S + "t").Select(x => x.Value)),
                    _ => raw ?? ""
                };
                if (value.Length == 0) continue;
                cells[col] = value;
                maxCol = Math.Max(maxCol, col);
            }
            if (cells.Count > 0) grid[r] = cells;
        }
        if (grid.Count == 0) throw new FileException("Trang tính đầu tiên của file Excel đang trống.");
        var sb = new StringBuilder("<div style=\"font-family:Arial,Helvetica,sans-serif;font-size:13px\"><table style=\"width:100%;border-collapse:collapse\">");
        foreach (var (_, cells) in grid)
        {
            sb.Append("<tr>");
            for (var col = 1; col <= maxCol; col++) sb.Append("<td style=\"padding:2px 6px;vertical-align:top\">").Append(cells.TryGetValue(col, out var v) ? E(v) : "").Append("</td>");
            sb.Append("</tr>");
        }
        return sb.Append("</table></div>").ToString();
    }

    private static int? Column(string? cellRef)
    {
        if (string.IsNullOrEmpty(cellRef)) return null;
        var n = 0;
        foreach (var ch in cellRef)
        {
            if (ch is >= 'A' and <= 'Z') n = n * 26 + (ch - 'A' + 1);
            else break;
        }
        return n == 0 ? null : n;
    }
}
