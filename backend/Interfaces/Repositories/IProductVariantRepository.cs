using es;

public interface IProductVariantRepository
    : IBaseRepository<ProductVariants>
{
    Task<ProductVariants?> GetByIdWithValuesAsync(int id);
    Task<List<ProductVariants>> GetAllProductVariantByIdsAsync(List<int> ProductVariantIds);

    Task<List<ProductVariants>> GetByProductIdAsync(int productId);

    Task<List<ProductVariants>> GetByProductIdWithValuesAsync(
        int productId);
    
    Task<List<int>> GetNotExistedProductAsync(List<int> ids);

    Task<bool> ExistsSkuAsync(int id, string sku);
    Task<List<PromotionProductVariantData>>GetPromotionDataByVariantIds(List<int> variantIds);
}