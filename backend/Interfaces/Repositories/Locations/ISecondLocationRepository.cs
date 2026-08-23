using es;

public interface ISecondLocationRepository : IBaseRepository<Ward>
{
    Task<List<Ward>> GetSecondLocationUnitByProvinceId(int provinceId,int firstUnitId);
}