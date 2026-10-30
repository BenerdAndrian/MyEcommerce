// s15v F&B 1e-2 (FB20a): chi tiền từ két của một ca bán tại cửa hàng cho việc của lõi (phiếu mua nhanh, sau này hoàn ứng).
// Điểm mở rộng: lõi không biết ca / két (module POS tùy chọn). Gói không có POS → NoStoreCashDrawer từ chối "chi từ két".
public sealed record DrawerPayOutRequest(int WarehouseId, int ShiftId, decimal Amount, string Currency, string Reason, string IdempotencyKey);

public interface IStoreCashDrawer
{
    // Ghi phiếu chi (PayOut) vào ca đang mở của cửa hàng bán từ kho `WarehouseId`; người đang đăng nhập phải là quản lý cửa hàng đó,
    // két phải đủ tiền. Chạy trong transaction của caller (bắt buộc) → id dòng tiền
    Task<int> PayOutAsync(DrawerPayOutRequest request, CancellationToken ct = default);
}

public sealed class NoStoreCashDrawer : IStoreCashDrawer
{
    public Task<int> PayOutAsync(DrawerPayOutRequest request, CancellationToken ct = default) =>
        throw new BadRequestException("Gói hiện tại không có két bán hàng tại cửa hàng: chọn chuyển khoản hoặc tiền ứng.");
}
