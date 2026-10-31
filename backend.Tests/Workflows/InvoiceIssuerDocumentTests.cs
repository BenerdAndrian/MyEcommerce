using System.Text;
using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// P5 (2026-10-31): chứng từ hồ sơ phát hành hóa đơn (01/TB-ĐKĐT…) — luồng tải lên / link tải / gỡ chưa có test.
// Kiểm file theo nội dung trước khi lên kho (không file mồ côi), link có hạn, gỡ trước khi duyệt xóa trên kho + giữ bản ghi, gỡ lặp không lỗi.
public class InvoiceIssuerDocumentTests
{
    private const int AdminId = 1;
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n% test document body\n%%EOF");

    private static IInvoiceIssuerDocumentService Documents(IServiceProvider sp) => sp.GetRequiredService<IInvoiceIssuerDocumentService>();

    private static IFormFile File(byte[] bytes, string name = "01-TB-DKDT.pdf", string contentType = "application/pdf") =>
        new FormFile(new MemoryStream(bytes), 0, bytes.Length, "File", name) { Headers = new HeaderDictionary(), ContentType = contentType };

    private static InvoiceIssuerDocumentUploadDto Upload(IFormFile? file, string? note = null,
        InvoiceIssuerDocumentKind kind = InvoiceIssuerDocumentKind.TaxAuthorityAcceptance) => new() { File = file, Kind = kind, Note = note };

    [Fact]
    public async Task Upload_validates_before_storage_and_removal_before_approval_deletes_the_file_but_keeps_the_record()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");
        var profileId = (await app.RunAsync(sp => sp.GetRequiredService<IInvoiceIssuerProfileService>()
            .UpsertAsync(null, InvoiceIssuerWorkflowTests.Shop()))).ProfileId;

        // Lỗi đầu vào: không file, loại lạ, hồ sơ không có, ghi chú dài, file giả PDF → không có gì lên kho
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Documents(sp).UploadAsync(profileId, Upload(null))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Documents(sp).UploadAsync(profileId,
            Upload(File(Pdf), kind: (InvoiceIssuerDocumentKind)99))));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Documents(sp).UploadAsync(profileId + 999, Upload(File(Pdf)))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Documents(sp).UploadAsync(profileId, Upload(File(Pdf), new string('x', 501)))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Documents(sp).UploadAsync(profileId,
            Upload(File(Encoding.ASCII.GetBytes("MZ fake executable renamed"), "01.pdf")))));
        Assert.Empty(app.Documents.Stored);

        var uploaded = await app.RunAsync(sp => Documents(sp).UploadAsync(profileId, Upload(File(Pdf), "  bản gốc  ")));
        Assert.Equal(("01-TB-DKDT.pdf", "application/pdf", (long)Pdf.Length, "bản gốc", AdminId),
            (uploaded.FileName, uploaded.ContentType, uploaded.SizeBytes, uploaded.Note, uploaded.UploadedByUserId));
        var stored = Assert.Single(app.Documents.Stored);
        Assert.Equal(Pdf, stored.Value);
        Assert.Single(await app.RunAsync(sp => Documents(sp).GetAsync(profileId)));

        // Link tải có hạn ngắn, mang tên file
        var link = await app.RunAsync(sp => Documents(sp).CreateDownloadLinkAsync(uploaded.DocumentId));
        Assert.Contains(Uri.EscapeDataString("01-TB-DKDT.pdf"), link.Url);
        Assert.InRange(link.ExpiresAt, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(61));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Documents(sp).CreateDownloadLinkAsync(uploaded.DocumentId + 999)));

        // Gỡ trước khi duyệt: xóa trên kho, bản ghi giữ lại (truy vết); gỡ lặp không gọi kho lần nữa; không còn link tải
        var removed = await app.RunAsync(sp => Documents(sp).RemoveAsync(uploaded.DocumentId));
        Assert.NotNull(removed.RemovedAt);
        Assert.Equal(stored.Key, Assert.Single(app.Documents.Deleted));
        Assert.Empty(app.Documents.Stored);
        await app.RunAsync(sp => Documents(sp).RemoveAsync(uploaded.DocumentId));
        Assert.Single(app.Documents.Deleted);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Documents(sp).CreateDownloadLinkAsync(uploaded.DocumentId)));
        await using var db = app.CreateDbContext();
        Assert.Equal(AdminId, (await db.Set<InvoiceIssuerDocument>().SingleAsync()).RemovedByUserId);
    }

    [Fact]
    public async Task Storage_failure_on_removal_leaves_the_document_active()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");
        var profileId = (await app.RunAsync(sp => sp.GetRequiredService<IInvoiceIssuerProfileService>()
            .UpsertAsync(null, InvoiceIssuerWorkflowTests.Shop()))).ProfileId;
        var uploaded = await app.RunAsync(sp => Documents(sp).UploadAsync(profileId, Upload(File(Pdf))));

        // Kho lỗi → không đánh dấu đã gỡ (gọi kho trước, ghi DB sau), thử lại được
        app.Documents.FailDelete = true;
        await Assert.ThrowsAsync<HttpRequestException>(() => app.RunAsync(sp => Documents(sp).RemoveAsync(uploaded.DocumentId)));
        Assert.Null((await app.RunAsync(sp => Documents(sp).GetAsync(profileId))).Single().RemovedAt);
        app.Documents.FailDelete = false;
        Assert.NotNull((await app.RunAsync(sp => Documents(sp).RemoveAsync(uploaded.DocumentId))).RemovedAt);
    }
}
