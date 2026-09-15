public interface IPackagingSpecService
{
    Task <PackagingResponseDto> GetProductPackagingSpecAsync(int id);
    Task <PackagingResponseDto> GetProductVariantPackagingSpecsAsync(int id);
    Task <List<PackagingResponseDto>> GetAllPackagingSpecsAsync();
    Task UpdateProductVariantPackagingSpecsAsync(int id,UpdatePackagingSpecDto dto);
    Task UpdateProductPackagingSpecsAsync(int id,UpdatePackagingSpecDto dto);
    Task<List<PackagingChange>> CheckoutReconcile(
    List<PackagingReconcileInput> inputs);
    
}