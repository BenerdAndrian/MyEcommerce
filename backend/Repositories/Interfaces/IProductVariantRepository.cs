using es;

public interface IProductVariantRepository
    : IBaseRepository<ProductVariants>
{
    Task<ProductVariants?> GetByIdWithValuesAsync(int id);

    Task<List<ProductVariants>> GetByProductIdAsync(int productId);

    Task<List<ProductVariants>> GetByProductIdWithValuesAsync(
        int productId);

    Task<bool> ExistsSkuAsync(int id, string sku);
}