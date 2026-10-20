using es;

public interface IPromotionVoucherRepository : IBaseRepository<PromotionVoucher>
{
    // Voucher kèm Promotion + Rules/Rewards/Targets (dùng cho checkout/promotion engine)
    Task<List<PromotionVoucher>> GetByVoucherIdsAsync(List<int> voucherIds);

}
