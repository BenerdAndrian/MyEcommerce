public interface IPackagingSpecRepository : IBaseRepository<PackagingSpec>
{
    Task<PackagingSpec?> GetByProductIdAsync(int productId);

    Task<PackagingSpec?> GetByProductVariantIdAsync(
        int productVariantId);
    
    Task<List<PackagingSpec>> GetByIdsAsync(
    List<int> ids);

    // Spec đơn vị (số lượng nhỏ nhất) của variant; nếu variant chưa có spec
    // riêng thì lấy spec cấp product.
    // s15r: có add-on đóng gói (addOnIds, hoặc theo phương án ship đang lập) → quy cách theo AddOnPackagingRules
    Task<PackagingSpec?> GetByProductVariantOrProductId(
        int productVariantId,
        int productId,
        IReadOnlyCollection<int>? addOnIds = null,
        int lineQuantity = 0);
}