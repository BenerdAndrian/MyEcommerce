public interface IProductVariantValueRepository : IBaseRepository<ProductVariantValue>
{
    Task<List<ProductVariantValue>> GetByProductVariantIdAsync(int productVariantId);
}