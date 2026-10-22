using System.Reflection;
using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// P5: gửi PO cho đối tác qua email (design/procurement.md §3 phương án B): trang in HTML an toàn (encode), chỉ PO đã chốt,
// email mặc định của đối tác, claim-before-send theo khóa (1 email dù gửi lại), lỗi nhà cung cấp email được ghi lại.
public class PurchaseOrderDispatchWorkflowTests
{
    private static IPurchaseOrderService Orders(IServiceProvider sp) => sp.GetRequiredService<IPurchaseOrderService>();

    private static async Task<(AppHarness App, PurchaseOrderDto Po)> PoAsync(string? partnerEmail = "ncc@partner.invalid")
    {
        var app = new AppHarness(new Dictionary<string, string?> { ["StoreProfile:Name"] = "Shop Test", ["StoreProfile:TaxCode"] = "0101234567" });
        app.ActAs(1, "Admin");
        var partner = await app.RunAsync(sp => sp.GetRequiredService<IPartnerService>().CreateAsync(new PartnerUpsertDto
            { Code = "MAIL", Name = "NCC <b>email</b>", PartnerType = PartnerType.Supplier, Email = partnerEmail }));
        var po = await app.RunAsync(sp => Orders(sp).CreateAsync(new PurchaseOrderUpsertDto
        {
            PartnerId = partner.PartnerId, WarehouseId = 1, OtherCosts = 20_000, Note = "<script>alert(1)</script>",
            Lines = [new() { ProductVariantId = 1, OrderedQty = 10, UnitPrice = 100_000, TaxRate = 10, SupplierSku = "NCC-01" }]
        }));
        return (app, po);
    }

    [Fact]
    public async Task Document_lists_lines_totals_and_encodes_user_text()
    {
        var (app, po) = await PoAsync();
        await using var _ = app;
        var html = await app.RunAsync(sp => Orders(sp).RenderDocumentAsync(po.PurchaseOrderId));

        Assert.Contains(po.Code, html);
        Assert.Contains("Shop Test", html);
        Assert.Contains("0101234567", html);
        Assert.Contains("NCC-01", html);
        Assert.Contains("1.120.000", html);   // tổng (vi-VN), VND không lẻ
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain("<b>email</b>", html);
    }

    [Fact]
    public async Task Sending_needs_an_issued_po_and_a_valid_address_and_is_idempotent_per_key()
    {
        var (app, po) = await PoAsync();
        await using var _ = app;
        var send = (SendPurchaseOrderDto dto) => app.RunAsync(sp => Orders(sp).SendToPartnerAsync(po.PurchaseOrderId, dto));

        await Assert.ThrowsAsync<BadRequestException>(() => send(new SendPurchaseOrderDto()));   // nháp
        await app.RunAsync(sp => Orders(sp).IssueAsync(po.PurchaseOrderId));
        await Assert.ThrowsAsync<BadRequestException>(() => send(new SendPurchaseOrderDto { To = "khong-phai-email" }));

        var first = await send(new SendPurchaseOrderDto { IdempotencyKey = "k1", Message = "Chào anh, gửi đơn <tháng 10>." });
        Assert.Equal((PurchaseOrderDispatchStatus.Sent, "ncc@partner.invalid"), (first.Status, first.To));
        var again = await send(new SendPurchaseOrderDto { IdempotencyKey = "k1" });
        Assert.Equal(first.DispatchId, again.DispatchId);
        var mail = Assert.Single(app.Emails.Sent);
        Assert.Equal($"Đơn đặt hàng {po.Code} - Shop Test", mail.Subject);
        Assert.Contains("&lt;tháng 10&gt;", mail.Body);
        // PDF đính kèm: tên theo mã PO, nội dung là PDF thật
        var file = Assert.Single(Assert.Single(app.Emails.Attachments));
        Assert.Equal(($"{po.Code}.pdf", "application/pdf"), (file.FileName, file.ContentType));
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(file.Content, 0, 5));

        // Nhà cung cấp email lỗi → ghi Failed (không 500), gửi lại bằng khóa mới tới địa chỉ khác
        app.Emails.FailNext = true;
        var failed = await send(new SendPurchaseOrderDto { IdempotencyKey = "k2" });
        Assert.Equal(PurchaseOrderDispatchStatus.Failed, failed.Status);
        Assert.Contains("smtp down", failed.Error);
        var retry = await send(new SendPurchaseOrderDto { IdempotencyKey = "k3", To = "ketoan@partner.invalid" });
        Assert.Equal(PurchaseOrderDispatchStatus.Sent, retry.Status);
        Assert.Equal(2, app.Emails.Sent.Count);

        var log = await app.RunAsync(sp => Orders(sp).ListDispatchesAsync(po.PurchaseOrderId));
        Assert.Equal(3, log.Count);
        Assert.All(log, x => Assert.True(x.PurchaseOrderVersion > 0));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Orders(sp).ListDispatchesAsync(999999)));

        // PO hủy → không gửi nữa
        await app.RunAsync(sp => Orders(sp).CancelAsync(po.PurchaseOrderId, "Đổi nhà cung cấp"));
        await Assert.ThrowsAsync<BadRequestException>(() => send(new SendPurchaseOrderDto()));
    }

    [Fact]
    public async Task Partner_without_email_needs_an_explicit_address()
    {
        var (app, po) = await PoAsync(partnerEmail: null);
        await using var _ = app;
        await app.RunAsync(sp => Orders(sp).IssueAsync(po.PurchaseOrderId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).SendToPartnerAsync(po.PurchaseOrderId, new SendPurchaseOrderDto())));
        var sent = await app.RunAsync(sp => Orders(sp).SendToPartnerAsync(po.PurchaseOrderId, new SendPurchaseOrderDto { To = "ban-hang@partner.invalid" }));
        Assert.Equal(PurchaseOrderDispatchStatus.Sent, sent.Status);
        await using var db = app.CreateDbContext();
        Assert.Null((await db.Set<PurchaseOrderDispatch>().SingleAsync()).IdempotencyKey);
    }

    [Fact]
    public async Task Pdf_embeds_the_vietnamese_font_and_renders_every_line()
    {
        var (app, po) = await PoAsync();
        await using var _ = app;
        // Thêm dòng để bảng sang trang thứ 2 (tiêu đề cột lặp lại)
        await app.RunAsync(sp => Orders(sp).UpdateDraftAsync(po.PurchaseOrderId, new PurchaseOrderUpsertDto
        {
            PartnerId = po.PartnerId, WarehouseId = 1, Note = "Giao hàng giờ hành chính, gọi trước 30 phút",
            Lines = Enumerable.Range(1, 3).Select(i => new PurchaseOrderLineInputDto
                { ProductVariantId = i, OrderedQty = i, UnitPrice = 12_345, Description = $"Áo thun cổ tròn màu đỏ đô #{i} — ưu đãi" }).ToList()
        }));
        var (fileName, pdf) = await app.RunAsync(sp => Orders(sp).RenderPdfAsync(po.PurchaseOrderId));

        Assert.Equal($"{po.Code}.pdf", fileName);
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(pdf, 0, 5));
        var raw = System.Text.Encoding.Latin1.GetString(pdf);
        Assert.Contains("Noto#20Sans", raw);        // font nhúng dạng subset (tên PDF: dấu cách = #20), không phụ thuộc font của máy
        Assert.Contains("/FontFile2", raw);         // TrueType nhúng
        Assert.True(pdf.Length > 5_000);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Orders(sp).RenderPdfAsync(999999)));
    }

    [Fact]
    public void Document_and_send_endpoints_are_admin_only()
    {
        Assert.Equal("Admin", typeof(PurchaseOrdersController).GetCustomAttribute<AuthorizeAttribute>()?.Roles);
        Assert.NotNull(typeof(PurchaseOrdersController).GetMethod("Send"));
        Assert.NotNull(typeof(PurchaseOrdersController).GetMethod("Document"));
        Assert.NotNull(typeof(PurchaseOrdersController).GetMethod("DocumentPdf"));
    }
}
