using ef;
using es;

public class PromotionCouponRepository : BaseRepository<PromotionCoupon>, IPromotionCouponRepository
{
    public PromotionCouponRepository(StoreDbContext _context):base(_context){}
}