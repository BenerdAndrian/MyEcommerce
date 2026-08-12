using es;

public interface IWardRepository : IBaseRepository<Ward>
{
    Task<List<Ward>> GetAllWardsByProvinceId(int provinceId);
    Task<bool> IsValidWardAsync(int? wardId, int? provinceId);
}