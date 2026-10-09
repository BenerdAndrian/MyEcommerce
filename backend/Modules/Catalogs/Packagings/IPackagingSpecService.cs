public interface IPackagingSpecService
{
    Task CreateProductPackagingSpec(int productid, CreatePackagingSpecDto dto);
    Task CreateProductVariantPackagingSpec(int productVariantid, CreatePackagingSpecDto dto);
    Task<PackagingResponseDto> GetProductPackagingSpecAsync(int id);
    Task<PackagingResponseDto> GetProductVariantPackagingSpecsAsync(int id);
    Task<List<PackagingResponseDto>> GetAllPackagingSpecsAsync();
    Task UpdateProductVariantPackagingSpecsAsync(int id, UpdatePackagingSpecDto dto);
    Task UpdateProductPackagingSpecsAsync(int id, UpdatePackagingSpecDto dto);
    Task<List<PackagingChange>> CheckoutReconcile(
    List<PackagingReconcileInput> inputs);
    Task<PackagingSpec> GetPackagingSpecByIdAndQuantityAsync(
    int productVariantId,
    int quantity);


}