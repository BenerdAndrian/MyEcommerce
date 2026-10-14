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
    Task<List<VoucherChange>> CheckoutReconcile(
    List<VoucherReconcileInput> inputs);
    
    // Lúc đặt hàng: giữ chỗ voucher (ReserveQuantity++), không SaveChanges
    Task UseVoucher(List<UserAppliedPromotionCache> appliedPromotions);
    // Order đặt trước khi có PromotionUsageReservation bị hủy: trả chỗ đã giữ + trả voucher
    // cho user, không SaveChanges. Order mới dùng IPromotionUsageService.
    Task ReleaseVouchersAsync(List<int> voucherIds, int userId);
    Task<bool> ValidateVoucherApplicationAsync(int voucherId, CheckoutSession session);

    Task<bool> ValidateVoucherRemoveAsync(int voucherId, CheckoutSession session);
    
    Task<List<UserAppliedPromotionCache>>
    RecalculateCheckoutVouchersAsync(
        List<int> voucherIds,
        CheckoutSession session);
}