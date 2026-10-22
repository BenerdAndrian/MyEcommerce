using System.Reflection;
using System.Text;
using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Chứng từ mua hàng P3b (user §12.6: file riêng tư, link ký có hạn, chỉ Admin): kiểm file theo nội dung, gắn đối tác/PO,
// không ghi trùng số, sửa / hủy / xóa file sau khi hủy, bù trừ file mồ côi khi không lưu được bản ghi.
public class PurchaseDocumentWorkflowTests
{
    private static IPurchaseDocumentService Docs(IServiceProvider sp) => sp.GetRequiredService<IPurchaseDocumentService>();

    private static readonly byte[] PdfBytes = Encoding.ASCII.GetBytes("%PDF-1.7\n% fake test document\n%%EOF");

    private static IFormFile File(string name, string contentType, byte[] content) =>
        new FormFile(new MemoryStream(content), 0, content.Length, "File", name) { Headers = new HeaderDictionary(), ContentType = contentType };

    private static async Task<(AppHarness App, int PartnerId, int PoId)> SetupAsync()
    {
        var app = new AppHarness();
        app.ActAs(1, "Admin");
        var partner = await app.RunAsync(sp => sp.GetRequiredService<IPartnerService>().CreateAsync(new PartnerUpsertDto { Code = "DOC", Name = "NCC chứng từ", PartnerType = PartnerType.Supplier }));
        var po = await app.RunAsync(sp => sp.GetRequiredService<IPurchaseOrderService>().CreateAsync(new PurchaseOrderUpsertDto
            { PartnerId = partner.PartnerId, WarehouseId = 1, Lines = [new() { ProductVariantId = 1, OrderedQty = 2, UnitPrice = 50_000 }] }));
        return (app, partner.PartnerId, po.PurchaseOrderId);
    }

    [Fact]
    public void File_rules_check_content_not_only_the_name()
    {
        const long max = 1024;
        Assert.Equal("pdf", PurchaseDocumentRules.ValidateFile("hd.PDF", "application/pdf", 10, "%PDF-1.4"u8, max));
        Assert.Equal("xml", PurchaseDocumentRules.ValidateFile("hd.xml", "text/xml", 10, [0xEF, 0xBB, 0xBF, (byte)' ', (byte)'<', (byte)'?'], max));
        Assert.Equal("png", PurchaseDocumentRules.ValidateFile("scan.png", "image/png", 10, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], max));
        Assert.Equal("jpg", PurchaseDocumentRules.ValidateFile("scan.jpeg", "image/jpeg", 10, [0xFF, 0xD8, 0xFF, 0xE0], max));

        Assert.Throws<BadRequestException>(() => PurchaseDocumentRules.ValidateFile("virus.pdf", "application/pdf", 10, "MZ\x90\0"u8, max));   // exe đổi tên
        Assert.Throws<BadRequestException>(() => PurchaseDocumentRules.ValidateFile("hd.pdf", "image/png", 10, "%PDF-1.4"u8, max));
        Assert.Throws<BadRequestException>(() => PurchaseDocumentRules.ValidateFile("hd.docx", "application/pdf", 10, "%PDF-1.4"u8, max));
        Assert.Throws<BadRequestException>(() => PurchaseDocumentRules.ValidateFile("hd.pdf", "application/pdf", 0, [], max));
        Assert.Throws<BadRequestException>(() => PurchaseDocumentRules.ValidateFile("hd.pdf", "application/pdf", max + 1, "%PDF-1.4"u8, max));

        Assert.Equal("hd 01.pdf", PurchaseDocumentRules.SafeFileName("..\\..\\hd 01.pdf"));
        Assert.Equal("document", PurchaseDocumentRules.SafeFileName("  "));
    }

    [Fact]
    public async Task Documents_are_private_unique_and_voided_not_deleted()
    {
        var (app, partnerId, poId) = await SetupAsync();
        await using var _ = app;

        // Gắn PO: đối tác lấy từ PO, tiền theo tiền tệ PO, không có URL công khai trong DTO
        var invoice = await app.RunAsync(sp => Docs(sp).UploadAsync(new PurchaseDocumentUploadDto
        {
            PurchaseOrderId = poId, Kind = PurchaseDocumentKind.SupplierInvoice, Series = " 1c26taa ", Number = "0000123",
            IssuedAt = DateTime.UtcNow.Date, AmountBeforeTax = 100_000.4m, TaxAmount = 10_000, File = File("HĐ 123.pdf", "application/pdf", PdfBytes)
        }));
        Assert.Equal((partnerId, "1C26TAA", "VND", 100_000m, true), (invoice.PartnerId, invoice.Series, invoice.Currency, invoice.AmountBeforeTax!.Value, invoice.FileAvailable));
        Assert.Equal(PdfBytes, Assert.Single(app.Documents.Stored).Value);
        await using (var db = app.CreateDbContext())
        {
            var row = await db.Set<PurchaseDocument>().SingleAsync();
            Assert.Equal(("raw", "authenticated"), (row.StorageResourceType, row.StorageDeliveryType));
            Assert.DoesNotContain("123", row.StoragePublicId);   // không lộ số hóa đơn trên kho
        }

        // Link tải: ký, có hạn (mặc định 5 phút)
        var link = await app.RunAsync(sp => Docs(sp).CreateDownloadLinkAsync(invoice.DocumentId));
        Assert.InRange(link.ExpiresAt, DateTime.UtcNow.AddMinutes(4), DateTime.UtcNow.AddMinutes(6));

        // Trùng loại + ký hiệu + số của cùng đối tác → 409, không có file nào được tải lên
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Docs(sp).UploadAsync(new PurchaseDocumentUploadDto
            { PartnerId = partnerId, Kind = PurchaseDocumentKind.SupplierInvoice, Series = "1C26TAA", Number = "0000123", File = File("lan2.pdf", "application/pdf", PdfBytes) })));
        Assert.Single(app.Documents.Stored);
        // Ký hiệu khác (năm mới, số chạy lại) → hợp lệ; hợp đồng khung không gắn PO
        await app.RunAsync(sp => Docs(sp).UploadAsync(new PurchaseDocumentUploadDto
            { PartnerId = partnerId, Kind = PurchaseDocumentKind.SupplierInvoice, Series = "1C27TAA", Number = "0000123", File = File("hd2027.pdf", "application/pdf", PdfBytes) }));
        var contract = await app.RunAsync(sp => Docs(sp).UploadAsync(new PurchaseDocumentUploadDto
            { PartnerId = partnerId, Kind = PurchaseDocumentKind.Contract, File = File("hop-dong.pdf", "application/pdf", PdfBytes) }));
        Assert.Null(contract.PurchaseOrderId);

        // Lỗi nghiệp vụ trước khi tải lên → không để lại file
        var otherPartner = await app.RunAsync(sp => sp.GetRequiredService<IPartnerService>().CreateAsync(new PartnerUpsertDto { Code = "DOC2", Name = "Xưởng khác", PartnerType = PartnerType.Manufacturer }));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Docs(sp).UploadAsync(new PurchaseDocumentUploadDto
            { PartnerId = otherPartner.PartnerId, PurchaseOrderId = poId, File = File("x.pdf", "application/pdf", PdfBytes) })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Docs(sp).UploadAsync(new PurchaseDocumentUploadDto
            { File = File("x.pdf", "application/pdf", PdfBytes) })));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Docs(sp).UploadAsync(new PurchaseDocumentUploadDto
            { PartnerId = 999999, File = File("x.pdf", "application/pdf", PdfBytes) })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Docs(sp).UploadAsync(new PurchaseDocumentUploadDto
            { PartnerId = partnerId, File = File("x.pdf", "application/pdf", Encoding.ASCII.GetBytes("not a pdf at all")) })));
        Assert.Equal(3, app.Documents.Stored.Count);

        // Sửa thông tin; không đổi đối tác
        var updated = await app.RunAsync(sp => Docs(sp).UpdateAsync(invoice.DocumentId, new PurchaseDocumentInfoDto
            { PurchaseOrderId = poId, Kind = PurchaseDocumentKind.SupplierInvoice, Series = "1C26TAA", Number = "0000124", Note = "sửa số" }));
        Assert.Equal(("0000124", "sửa số", (decimal?)null), (updated.Number, updated.Note, updated.AmountBeforeTax));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Docs(sp).UpdateAsync(invoice.DocumentId, new PurchaseDocumentInfoDto { PartnerId = otherPartner.PartnerId })));

        var byPo = await app.RunAsync(sp => Docs(sp).QueryAsync(new PurchaseDocumentQueryDto { PurchaseOrderId = poId }));
        Assert.Equal(invoice.DocumentId, Assert.Single(byPo.Items).DocumentId);

        // Hủy: cần lý do, ẩn khỏi danh sách mặc định, số được ghi lại; bản ghi + file còn (truy vết)
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Docs(sp).DeleteFileAsync(invoice.DocumentId)));   // chưa hủy
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Docs(sp).VoidAsync(invoice.DocumentId, " ")));
        var voided = await app.RunAsync(sp => Docs(sp).VoidAsync(invoice.DocumentId, "Tải nhầm"));
        Assert.NotNull(voided.VoidedAt);
        Assert.Equal(2, (await app.RunAsync(sp => Docs(sp).QueryAsync(new PurchaseDocumentQueryDto { PartnerId = partnerId }))).TotalItems);
        Assert.Equal(3, (await app.RunAsync(sp => Docs(sp).QueryAsync(new PurchaseDocumentQueryDto { PartnerId = partnerId, IncludeVoided = true }))).TotalItems);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Docs(sp).UpdateAsync(invoice.DocumentId, new PurchaseDocumentInfoDto())));
        await app.RunAsync(sp => Docs(sp).UploadAsync(new PurchaseDocumentUploadDto
            { PurchaseOrderId = poId, Kind = PurchaseDocumentKind.SupplierInvoice, Series = "1C26TAA", Number = "0000124", File = File("dung.pdf", "application/pdf", PdfBytes) }));

        // Xóa file sau khi hủy: kho lỗi → bản ghi chưa đổi; thành công → file mất, link bị từ chối, bản ghi còn
        app.Documents.FailDelete = true;
        await Assert.ThrowsAsync<HttpRequestException>(() => app.RunAsync(sp => Docs(sp).DeleteFileAsync(invoice.DocumentId)));
        Assert.True((await app.RunAsync(sp => Docs(sp).GetAsync(invoice.DocumentId))).FileAvailable);
        app.Documents.FailDelete = false;
        var purged = await app.RunAsync(sp => Docs(sp).DeleteFileAsync(invoice.DocumentId));
        Assert.False(purged.FileAvailable);
        Assert.Single(app.Documents.Deleted);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Docs(sp).CreateDownloadLinkAsync(invoice.DocumentId)));
        await app.RunAsync(sp => Docs(sp).DeleteFileAsync(invoice.DocumentId));   // lần 2: không gọi kho nữa
        Assert.Single(app.Documents.Deleted);
    }

    [Fact]
    public async Task Failed_save_removes_the_uploaded_file()
    {
        var (app, partnerId, _) = await SetupAsync();
        await using var _d = app;

        app.SaveFailure.FailNextSave = true;
        await Assert.ThrowsAsync<DbUpdateException>(() => app.RunAsync(sp => Docs(sp).UploadAsync(new PurchaseDocumentUploadDto
            { PartnerId = partnerId, Kind = PurchaseDocumentKind.DeliveryNote, File = File("pgh.pdf", "application/pdf", PdfBytes) })));
        Assert.Empty(app.Documents.Stored);
        Assert.Single(app.Documents.Deleted);
    }

    [Fact]
    public void Documents_api_is_admin_only()
    {
        var authorize = typeof(PurchaseDocumentsController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal("Admin", authorize?.Roles);
        Assert.DoesNotContain(typeof(PurchaseDocumentsController).GetMethods(), m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null);
    }
}
