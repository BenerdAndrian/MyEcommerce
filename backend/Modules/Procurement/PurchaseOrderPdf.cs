using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

// Font cho mọi PDF của hệ thống: Noto Sans (SIL OFL 1.1, Assets/Fonts) nhúng trong assembly → chạy giống nhau trên
// Windows / Linux / container, đủ dấu tiếng Việt, không phụ thuộc font của máy (Arial của Windows không được phân phối lại).
public sealed class PdfFontResolver : IFontResolver
{
    public const string Family = "Noto Sans";
    private const string RegularFace = "NotoSans-Regular";
    private const string BoldFace = "NotoSans-Bold";

    private static readonly object Gate = new();

    // ⚙️ GlobalFontSettings là static toàn tiến trình và chỉ gán được 1 lần → gán có khóa, idempotent
    public static void EnsureRegistered()
    {
        if (GlobalFontSettings.FontResolver is PdfFontResolver)
            return;
        lock (Gate)
        {
            if (GlobalFontSettings.FontResolver is not PdfFontResolver)
                GlobalFontSettings.FontResolver = new PdfFontResolver();
        }
    }

    // Mọi họ font (kể cả mặc định nội bộ của MigraDoc) → Noto Sans; nghiêng dùng bản thường (PDFsharp giả lập nghiêng)
    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
        new(isBold ? BoldFace : RegularFace, mustSimulateBold: false, mustSimulateItalic: isItalic);

    public byte[]? GetFont(string faceName)
    {
        using var stream = typeof(PdfFontResolver).Assembly.GetManifestResourceStream($"Fonts.{faceName}.ttf")
            ?? throw new InvalidOperationException($"Thiếu font nhúng Fonts.{faceName}.ttf (backend.csproj EmbeddedResource).");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}

// P5: PO dạng PDF (đính kèm email gửi đối tác, tải về) — vẽ từ cùng PurchaseOrderPrintModel với bản HTML.
public static class PurchaseOrderPdf
{
    public static byte[] Render(PurchaseOrderPrintModel model)
    {
        PdfFontResolver.EnsureRegistered();

        var document = new Document();
        document.Info.Title = model.Code;
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = PdfFontResolver.Family;
        normal.Font.Size = 9;

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.LeftMargin = section.PageSetup.RightMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.TopMargin = section.PageSetup.BottomMargin = Unit.FromCentimeter(1.5);

        var title = section.AddParagraph($"{model.Title} {model.Code}");
        title.Format.Font.Size = 15;
        title.Format.Font.Bold = true;
        title.Format.SpaceAfter = Unit.FromPoint(8);

        var header = section.AddTable();
        header.AddColumn(Unit.FromCentimeter(4.5));
        header.AddColumn(Unit.FromCentimeter(13.5));
        foreach (var (label, value) in model.Header)
        {
            var row = header.AddRow();
            row.Cells[0].AddParagraph(label).Format.Font.Bold = true;
            row.Cells[1].AddParagraph(value);
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromPoint(6);

        // # | Mã | Tên | SL | Đơn giá | CK | VAT | Thành tiền — tổng 18 cm (A4 trừ lề)
        double[] widths = [0.8, 2.6, 4.6, 1.3, 2.4, 2.0, 1.3, 3.0];
        var lines = section.AddTable();
        lines.Borders.Width = 0.5;
        lines.Borders.Color = Colors.Gray;
        foreach (var width in widths)
            lines.AddColumn(Unit.FromCentimeter(width));

        var head = lines.AddRow();
        head.HeadingFormat = true;   // lặp lại tiêu đề cột khi bảng sang trang
        head.Shading.Color = Colors.LightGray;
        for (var i = 0; i < PurchaseOrderDocument.LineHeaders.Length; i++)
        {
            var paragraph = head.Cells[i].AddParagraph(PurchaseOrderDocument.LineHeaders[i]);
            paragraph.Format.Font.Bold = true;
            if (i >= 3) paragraph.Format.Alignment = ParagraphAlignment.Right;
        }

        foreach (var line in model.Lines)
        {
            var row = lines.AddRow();
            string[] cells = [line.Number.ToString(), line.Code, line.Name, line.Quantity, line.UnitPrice, line.Discount, line.TaxRate, line.LineTotal];
            for (var i = 0; i < cells.Length; i++)
            {
                var paragraph = row.Cells[i].AddParagraph(cells[i]);
                if (i >= 3) paragraph.Format.Alignment = ParagraphAlignment.Right;
            }
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromPoint(6);
        var totals = section.AddTable();
        totals.Rows.LeftIndent = Unit.FromCentimeter(10);
        totals.AddColumn(Unit.FromCentimeter(4));
        totals.AddColumn(Unit.FromCentimeter(4));
        for (var i = 0; i < model.Totals.Count; i++)
        {
            var (label, value) = model.Totals[i];
            var row = totals.AddRow();
            var isGrand = i == model.Totals.Count - 1;
            var labelParagraph = row.Cells[0].AddParagraph(label);
            var valueParagraph = row.Cells[1].AddParagraph(value);
            valueParagraph.Format.Alignment = ParagraphAlignment.Right;
            labelParagraph.Format.Font.Bold = valueParagraph.Format.Font.Bold = isGrand;
        }

        if (model.Note != null)
        {
            var note = section.AddParagraph();
            note.Format.SpaceBefore = Unit.FromPoint(10);
            note.AddFormattedText("Ghi chú: ", TextFormat.Bold);
            note.AddText(model.Note);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var output = new MemoryStream();
        renderer.PdfDocument.Save(output, closeStream: false);
        return output.ToArray();
    }
}
