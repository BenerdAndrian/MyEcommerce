public interface IProductVariantSpecificationRepository
    : IBaseRepository<ProductVariantSpecification>
{
    Task<List<ProductVariantSpecification>>
        GetByProductVariantIdAsync(int productVariantId);

    Task<ProductVariantSpecification?>
        GetByIdWithSpecificationAsync(int id);

    Task<bool> ExistsAsync(
        int productVariantId,
        int specificationId);
}