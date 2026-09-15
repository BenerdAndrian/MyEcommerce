public interface IPackagingSpecRepository : IBaseRepository<PackagingSpec>
{
    Task<PackagingSpec?> GetByProductIdAsync(int productId);

    Task<PackagingSpec?> GetByProductVariantIdAsync(
        int productVariantId);
}