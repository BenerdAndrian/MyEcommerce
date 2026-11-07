using Microsoft.AspNetCore.Http;

// Ảnh minh chứng khách gửi kèm yêu cầu đổi / trả. Lưu RIÊNG TƯ (có thể lộ nhãn vận đơn, SĐT, địa chỉ, nhà khách):
// không có URL công khai; chủ yêu cầu / Admin / kho được phân công xem bằng link ký có hạn (user duyệt 2026-11-07).
public interface IAftersaleImageService
{
    // Kiểm số lượng, dung lượng và chữ ký file TRƯỚC khi lưu yêu cầu (ảnh sai → 400, không tạo yêu cầu thiếu ảnh)
    Task EnsureValidAsync(IReadOnlyCollection<IFormFile>? files, CancellationToken cancellationToken = default);

    // Tải lên kho riêng tư + ghi AfterSaleImages; lưu DB lỗi → xóa các file vừa tải
    Task UploadAfterSaleImagesAsync(int afterSaleId, IReadOnlyCollection<IFormFile> files, CancellationToken cancellationToken = default);

    // Link xem ảnh theo thứ tự tải (link ký sống AfterSales:Photos:LinkMinutes); người gọi đã kiểm quyền xem yêu cầu
    Task<List<string>> GetImageUrlsAsync(int afterSaleId);
}

// Cấu hình hạ tầng ảnh minh chứng đổi / trả (không phải giá trị kinh doanh)
public class AfterSalePhotoOptions
{
    public const string SectionName = "AfterSales:Photos";

    public int MaxImages { get; set; } = 5;
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;
    // Link xem sống ngắn: lộ link (log, chụp màn hình) chỉ dùng được ít phút; trang chi tiết lấy link mới mỗi lần tải
    public int LinkMinutes { get; set; } = 15;
    public string Folder { get; set; } = "after-sale-photos";
}
