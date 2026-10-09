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
}