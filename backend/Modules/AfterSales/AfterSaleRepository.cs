using ef;

public class AfterSaleRepository : BaseRepository<AfterSales>,IAfterSaleService
{
    public AfterSaleRepository(StoreDbContext _context) : base(_context)
    {
        
    }
    
}