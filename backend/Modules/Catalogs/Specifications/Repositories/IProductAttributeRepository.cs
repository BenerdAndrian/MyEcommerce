public interface IProductAttributeRepository
    : IBaseRepository<ProductAttribute>
{
    Task<List<ProductAttribute>> GetByProductIdAsync(
        int productId);

    Task<ProductAttribute?> GetByIdWithAttributeAsync(
        int productId,
        int id);

    Task<bool> ExistsAsync(
        int productId,
        int attributeId);
}