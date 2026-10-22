// Khi sửa một địa chỉ đã lưu (kho, địa chỉ nhận hàng) có phải geocode lại (preview token) không. Một luật cho mọi nơi
// (s15i: trước đây địa chỉ khách luôn bắt preview kể cả khi chỉ đổi tên/SĐT người nhận, còn kho thì không).
//  - Đổi địa chỉ → tọa độ cũ không còn đúng → bắt buộc preview.
//  - Chưa có tọa độ (dữ liệu cũ / seed) → bắt buộc preview (quy tắc user 2026-10-22: kho phải có tọa độ).
//  - Gửi preview khi địa chỉ không đổi → chỉnh lại vị trí (kéo ghim trên bản đồ).
//  - Còn lại: giữ tọa độ cũ.
public static class RelocationRules
{
    public static bool MustRelocate(bool addressChanged, bool hasCoordinates, bool previewGiven) =>
        addressChanged || !hasCoordinates || previewGiven;

    // Lỗi khi phải geocode lại mà không có preview
    public static string MissingPreviewMessage(bool addressChanged, string subject) =>
        addressChanged
            ? "Địa chỉ đã thay đổi. Vui lòng thực hiện geocoding preview trước."
            : $"{subject} chưa có tọa độ. Vui lòng thực hiện geocoding preview cho địa chỉ trước.";
}
