public interface IVoucherService
{
    Task<PagedResult<VoucherResponseDto>>
        GetAllVouchers(QueryVoucherDto dto);

    Task<VoucherDetailResponseDto>
        GetVoucherById(int id);

    Task<IEnumerable<OrderResponseDto>>
        GetVoucherOrders(int id);

    Task<IEnumerable<UserVoucherResponseDto>>
        GetVoucherUsers(int id);

    Task<VoucherResponseDto>
        CreateVoucher(CreateVoucherDto dto);

    Task<VoucherResponseDto>
        UpdateVoucher(
            int id,
            UpdateVoucherDto dto);

    Task DeleteVoucher(int id);

    Task AssignVoucherToUser(
        int userId,
        int voucherId);

    Task RemoveVoucherFromUser(
        int userId,
        int voucherId);

    
    // Order đặt trước khi có PromotionUsageReservation bị hủy: trả chỗ đã giữ + trả voucher
    // cho user, không SaveChanges. Order mới dùng IPromotionUsageService.
    Task ReleaseVouchersAsync(List<int> voucherIds, int userId);
    Task<List<MyVoucherDto>> GetMyVouchersAsync(bool usableOnly);
}
