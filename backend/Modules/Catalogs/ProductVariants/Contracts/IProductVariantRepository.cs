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
    // Mã quét → variant id: mã chính, rồi mã phụ, rồi SKU
    Task<(int VariantId, string MatchedBy)?> FindIdByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<ProductVariants?> GetForLookupAsync(int id, CancellationToken cancellationToken = default);

    // Số đã bán: cộng (bán) / trừ (hàng trả nhập lại kho) thẳng trong DB, không xuống dưới 0
    Task ChangeSoldQuantityAsync(int productVariantId, int delta);
    Task<List<PromotionProductVariantData>>GetPromotionDataByVariantIds(List<int> variantIds);
}