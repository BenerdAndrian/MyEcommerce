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
    
    Task<bool> ValidateVoucherApplicationAsync(int voucherId, CheckoutSession session);

    Task<bool> ValidateVoucherRemoveAsync(int voucherId, CheckoutSession session);
    
    Task<List<UserAppliedPromotionCache>>
    RecalculateCheckoutVouchersAsync(
        List<int> voucherIds,
        CheckoutSession session);
}