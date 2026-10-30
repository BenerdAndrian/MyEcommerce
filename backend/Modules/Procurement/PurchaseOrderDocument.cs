using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;

// Thông tin shop in trên chứng từ gửi đối tác (cấu hình, không hardcode)
public class StoreProfileOptions
{
    public const string SectionName = "StoreProfile";

    public string Name { get; set; } = "";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? TaxCode { get; set; }
}

// Nội dung PO đã định dạng (chữ thô, chưa encode) — một chỗ quyết định in gì; HTML và PDF chỉ khác cách vẽ
public sealed record PurchaseOrderPrintModel(
    string Title,
    string Code,
    IReadOnlyList<(string Label, string Value)> Header,
    IReadOnlyList<PurchaseOrderPrintLine> Lines,
    IReadOnlyList<(string Label, string Value)> Totals,
    string? Note);

public sealed record PurchaseOrderPrintLine(int Number, string Code, string Name, string Quantity, string UnitPrice, string Discount, string TaxRate, string LineTotal);

// P5: chứng từ PO (thuần, không I/O): email HTML + trang in, và PDF đính kèm (PurchaseOrderPdf).
public static class PurchaseOrderDocument
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    // Encode < > & " ' nhưng giữ chữ tiếng Việt (WebUtility.HtmlEncode đổi "á" thành &#225;)
    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(UnicodeRanges.All);

    public static readonly string[] LineHeaders = ["#", "Mã hàng", "Tên hàng", "SL", "Đơn giá", "Chiết khấu", "VAT %", "Thành tiền"];

    public static string Subject(PurchaseOrder po, string shopName) =>
        $"Đơn đặt hàng {po.Code}{(string.IsNullOrWhiteSpace(shopName) ? "" : " - " + shopName.Trim())}";

    public static string PdfFileName(PurchaseOrder po) => $"{po.Code}.pdf";

    public static PurchaseOrderPrintModel BuildModel(PurchaseOrder po, Warehouse? warehouse, StoreProfileOptions shop)
    {
        var decimals = CurrencyPrecision.GetDecimals(po.Currency);
        string Money(decimal value) => value.ToString("N" + decimals, Vi) + " " + po.Currency;
        static string Date(DateTime? value) => value?.ToString("dd/MM/yyyy", Vi) ?? "—";
        static string Join(params string?[] parts) => string.Join(" / ", parts.Where(x => !string.IsNullOrWhiteSpace(x)));

        var header = new List<(string, string)>
        {
            ("Bên đặt", shop.Name),
            ("Địa chỉ", shop.Address ?? ""),
            ("Điện thoại / Email", Join(shop.Phone, shop.Email)),
            ("MST", shop.TaxCode ?? ""),
            ("Nhà cung cấp", (po.Partner?.Name ?? "") + (string.IsNullOrWhiteSpace(po.Partner?.TaxCode) ? "" : " — MST " + po.Partner!.TaxCode)),
            ("Liên hệ", Join(po.Partner?.ContactName, po.Partner?.Phone, po.Partner?.Email)),
            ("Giao tới kho", warehouse == null ? "" : $"{warehouse.WarehouseName} — {warehouse.AddressDetail}"
                + (string.IsNullOrWhiteSpace(warehouse.ContactPhone) ? "" : $" (ĐT {warehouse.ContactPhone})")),
            ("Ngày đặt", Date(po.IssuedAt ?? po.CreatedAt)),
            ("Ngày giao dự kiến", Date(po.ExpectedAt)),
            ("Điều khoản thanh toán", po.PaymentTerms ?? "")
        };

        var lines = po.Lines.OrderBy(x => x.Id).Select((line, index) => new PurchaseOrderPrintLine(
            index + 1,
            line.SupplierSku ?? line.ProductVariant?.SKU ?? "",
            line.Description ?? line.ProductVariant?.Product?.ProductName ?? "",
            // 1e-1 (FB4): in theo đơn vị mua — "3 thùng (90)" và giá 1 thùng
            line.PurchaseQty is { } purchaseQty ? $"{purchaseQty.ToString("N0", Vi)} {line.PurchaseUnitName} ({line.OrderedQty.ToString("N0", Vi)})" : line.OrderedQty.ToString("N0", Vi),
            Money(line.PurchaseUnitPrice ?? line.UnitPrice),
            Money(line.DiscountAmount),
            line.TaxRate.ToString("0.##", Vi),
            Money(line.LineTotal))).ToList();

        var totals = new List<(string, string)>
        {
            ("Tạm tính", Money(po.SubTotal)),
            ("Chiết khấu", Money(po.DiscountTotal)),
            ("Thuế", Money(po.TaxTotal)),
            ("Chi phí khác", Money(po.OtherCosts)),
            ("Tổng cộng", Money(po.GrandTotal))
        };

        var title = po.Kind == PurchaseKind.Manufacturing ? "ĐƠN ĐẶT GIA CÔNG" : "ĐƠN ĐẶT HÀNG";
        return new PurchaseOrderPrintModel(title, po.Code, header, lines, totals, string.IsNullOrWhiteSpace(po.Note) ? null : po.Note.Trim());
    }

    // Mọi giá trị người dùng nhập đều encode (tên hàng / ghi chú / lời nhắn có thể chứa thẻ HTML)
    public static string RenderHtml(PurchaseOrderPrintModel model, string? message = null)
    {
        static string E(string? value) => Encoder.Encode(value ?? "");
        static string Row(string label, string value) => $"<tr><td>{label}</td><td>{value}</td></tr>";

        var html = new StringBuilder();
        html.Append("<!doctype html><html lang=\"vi\"><head><meta charset=\"utf-8\"><title>").Append(E(model.Code)).Append("</title>")
            .Append("<style>body{font-family:Arial,sans-serif;font-size:13px;color:#222;max-width:900px;margin:auto}")
            .Append("table{border-collapse:collapse;width:100%}th,td{border:1px solid #999;padding:6px;text-align:left}")
            .Append("td.n,th.n{text-align:right}.meta td{border:none;padding:2px 6px}h1{font-size:20px}</style></head><body>");

        if (!string.IsNullOrWhiteSpace(message))
            html.Append("<p style=\"white-space:pre-line\">").Append(E(message.Trim())).Append("</p><hr>");

        html.Append("<h1>").Append(E(model.Title)).Append(' ').Append(E(model.Code)).Append("</h1><table class=\"meta\">");
        foreach (var (label, value) in model.Header)
            html.Append(Row(E(label), E(value)));
        html.Append("</table><br><table><thead><tr>");
        for (var i = 0; i < PurchaseOrderDocument.LineHeaders.Length; i++)
            html.Append(i >= 3 ? "<th class=\"n\">" : "<th>").Append(E(LineHeaders[i])).Append("</th>");
        html.Append("</tr></thead><tbody>");

        foreach (var line in model.Lines)
        {
            html.Append("<tr><td>").Append(line.Number).Append("</td><td>").Append(E(line.Code)).Append("</td><td>").Append(E(line.Name)).Append("</td>");
            foreach (var cell in new[] { line.Quantity, line.UnitPrice, line.Discount, line.TaxRate, line.LineTotal })
                html.Append("<td class=\"n\">").Append(E(cell)).Append("</td>");
            html.Append("</tr>");
        }

        html.Append("</tbody></table><br><table class=\"meta\" style=\"width:auto;margin-left:auto\">");
        for (var i = 0; i < model.Totals.Count; i++)
        {
            var (label, value) = model.Totals[i];
            html.Append(i == model.Totals.Count - 1 ? Row($"<b>{E(label)}</b>", $"<b>{E(value)}</b>") : Row(E(label), E(value)));
        }
        html.Append("</table>");

        if (model.Note != null)
            html.Append("<p><b>Ghi chú:</b> ").Append(E(model.Note)).Append("</p>");

        return html.Append("</body></html>").ToString();
    }
}
