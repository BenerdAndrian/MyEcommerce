using es;

public interface IVoucherRepository
    : IBaseRepository<PromotionVoucher>
{
    Task<PagedResult<VoucherResponseDto>> QueryVouchers(
        QueryVoucherDto dto);

    Task<PromotionVoucher?> GetVoucherByIdAsync(int id);

    Task<bool> VoucherNameExistsAsync(
        string voucherName,
        int? excludeId = null);

    Task<bool> VoucherCodeExistsAsync(
        string voucherCode,
        int? excludeId = null);

    Task<IEnumerable<PromotionVoucher>>
        GetVoucherByPromotionIdAsync(int promotionId);

    Task<int> GetAssignedCountAsync(int voucherId);

    Task<int> GetUsedCountAsync(int voucherId);

    // Voucher (tracked) kèm Promotion, dùng khi giữ chỗ voucher lúc đặt hàng
    Task<List<PromotionVoucher>> GetVoucherByIdsAsync(List<int> voucherIds);
}
