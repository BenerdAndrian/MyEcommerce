public interface IPackagingSpecRepository : IBaseRepository<PackagingSpec>
{
    Task<PackagingSpec?> GetByProductIdAsync(int productId);

    Task<PackagingSpec> GetByProductVariantIdAndQuantity(int productVariantId, int quantity);

    Task<PackagingSpec?> GetByProductVariantIdAsync(
        int productVariantId);
    Task<PackagingSpec?> GetByProductVariantIdAndMaxApplicableQuantity(
    int productVariantId,
    int maxQuantity);
    
    Task<List<PackagingSpec>> GetByIdsAsync(
    List<int> ids);

    // Spec đơn vị (số lượng nhỏ nhất) của variant; nếu variant chưa có spec
    // riêng thì lấy spec cấp product.
    Task<PackagingSpec?> GetByProductVariantOrProductId(
        int productVariantId,
        int productId);
}