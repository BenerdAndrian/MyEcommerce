using es;

public interface IProductOptionRepository
    : IBaseRepository<ProductOptions>
{
    Task<List<ProductOptions>> GetByProductIdAsync(int productId);
    Task<ProductOptions?> GetWithValuesAsync(int productOptionId);
    Task<List<ProductOptions>>GetProductOptionByIdsAsync(List<int> optionIds);

    Task<bool> ExistsAsync(int productId, string optionName);
}