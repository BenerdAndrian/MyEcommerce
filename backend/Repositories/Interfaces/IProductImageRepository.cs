using ef;
using es;

public interface IProductImageRepository
    : IBaseRepository<ProductImage>
{
    Task<List<ProductImage>> GetByProductIdAsync(int productId);

    Task<bool> ExistsAsync(int productImageId);

    Task<ProductImage?> GetPrimaryByProductIdAsync(int productId);

    Task ClearPrimaryAsync(int productId);

    Task<List<ProductImage>> GetProductImgByIDAsync(int productID);
}