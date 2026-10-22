// Kho file riêng tư cho chứng từ (hợp đồng, hóa đơn đầu vào...). Khác ICloudStorageService (ảnh công khai):
// file không có URL công khai, chỉ tải qua link ký có hạn do backend cấp cho người có quyền.
public interface IPrivateDocumentStorage
{
    Task<StoredDocumentRef> UploadAsync(Stream content, string fileName, string format, string folder, CancellationToken cancellationToken = default);

    // Link tải ký, hết hạn lúc expiresAt (UTC)
    string CreateDownloadUrl(StoredDocumentRef document, string downloadFileName, DateTime expiresAt);

    // "Không tìm thấy" = coi như đã xóa
    Task DeleteAsync(StoredDocumentRef document, CancellationToken cancellationToken = default);
}

// Đủ để tìm lại file trên kho (Cloudinary: public id + resource type + delivery type)
public record StoredDocumentRef(string PublicId, string ResourceType, string DeliveryType);
