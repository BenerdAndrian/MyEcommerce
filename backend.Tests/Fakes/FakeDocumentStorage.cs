// Kho chứng từ riêng tư giả cho AppHarness: giữ file trong bộ nhớ, link "ký" chứa hạn để test đọc lại.
public sealed class FakeDocumentStorage : IPrivateDocumentStorage
{
    public Dictionary<string, byte[]> Stored { get; } = [];
    public List<string> Deleted { get; } = [];
    // Cho test bù trừ / kho lỗi
    public bool FailDelete { get; set; }

    public async Task<StoredDocumentRef> UploadAsync(Stream content, string fileName, string format, string folder, CancellationToken cancellationToken = default)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        var publicId = $"{folder}/{Guid.NewGuid():N}.{format}";
        Stored[publicId] = copy.ToArray();
        return new StoredDocumentRef(publicId, "raw", "authenticated");
    }

    public string CreateDownloadUrl(StoredDocumentRef document, string downloadFileName, DateTime expiresAt) =>
        $"https://files.invalid/{document.PublicId}?name={Uri.EscapeDataString(downloadFileName)}&expires={expiresAt:o}";

    public Task DeleteAsync(StoredDocumentRef document, CancellationToken cancellationToken = default)
    {
        if (FailDelete)
            throw new HttpRequestException("storage down");
        Stored.Remove(document.PublicId);
        Deleted.Add(document.PublicId);
        return Task.CompletedTask;
    }
}
