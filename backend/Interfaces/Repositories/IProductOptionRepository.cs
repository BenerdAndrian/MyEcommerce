using es;

public interface IProductOptionRepository
    : IBaseRepository<ProductOptions>
{
    Task<List<ProductOptions>> GetByProductIdAsync(int productId);

    Task<bool> ExistsAsync(int productId, string optionName);
}