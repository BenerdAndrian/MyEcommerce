
public interface IAfterSaleImageRepository : IBaseRepository<AfterSaleImages>
{
    Task AddRangeAsync(List<AfterSaleImages> afterImages);
    
}