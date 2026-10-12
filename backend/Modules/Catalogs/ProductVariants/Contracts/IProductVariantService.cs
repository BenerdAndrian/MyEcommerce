public interface IProductVariantService
{
    Task<GetProductVariantResponseDto> CreateAsync(
        int productId,
        CreateProductVariantDto dto);

    Task<List<GetProductVariantResponseDto>> GetByProductIdAsync(
        int productId);

    Task<GetProductVariantOptionValueResponseDto> GetProductVariantDetailByProductId(
        int productVariantId);

    Task<GetProductVariantResponseDto> UpdateAsync(
        int id,
        UpdateProductVariantDto dto);

    Task DeleteAsync(int id);


    Task<List<ProductVariantChange>>
        CheckoutReconcile(
            List<ProductReconcileInput> inputs);
    Task<List<CheckoutProductUpdate>> GetCheckoutProductUpdatesAsync(
    List<int> productVariantIds);
}