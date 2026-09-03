using ef;
using es;

public class PromotionVoucherRepository : BaseRepository<PromotionVoucher>, IPromotionVoucherRepository
{
    public PromotionVoucherRepository(StoreDbContext _context):base(_context){}
}