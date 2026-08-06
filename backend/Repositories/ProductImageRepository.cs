using System.Collections.Concurrent;
using ef;
using Microsoft.EntityFrameworkCore;

public class ProductImageRepository
{
    private readonly StoreDbContext _storeDbContext;
    public ProductImageRepository(StoreDbContext storeDbContext)
    {
        _storeDbContext = storeDbContext;
    }

    public async Task SaveImageProduct(ProductImage image)
    {
        await _storeDbContext.ProductImages.AddAsync(image);

        await _storeDbContext.SaveChangesAsync();
    }

    public async Task<List<ProductImage>> GetProductImages(int productID)
    {
        var images = await _storeDbContext.ProductImages.Where(productImg => productImg.ProductID == productID).ToListAsync();
        return images;
    }

    public async Task<bool> IsImageExist(int productImageID)
    {
        var isImgExist = await _storeDbContext.ProductImages.AnyAsync(x => x.ProductImageID == productImageID);
        return isImgExist;
    }
    public async Task<ProductImage> GetProductImgByProductImgID(int productImageID)
    {
        var productImage = await _storeDbContext.ProductImages.FirstOrDefaultAsync(x => x.ProductImageID == productImageID);
        if (productImage == null) return null;
        return productImage;
    }
    public async Task DeleteProductImage(int productImageID)
    {
        await _storeDbContext.ProductImages.Where(x => x.ProductImageID == productImageID).ExecuteDeleteAsync();
    }
}