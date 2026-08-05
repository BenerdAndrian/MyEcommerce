using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ProductRepository
{
    private readonly StoreDbContext _storeDbContext;

    public ProductRepository(StoreDbContext storeDbContext)
    {
        _storeDbContext = storeDbContext;
    }
    public async Task<List<Product>> GetAllProducts()
    {
        var products = await _storeDbContext.Products.ToListAsync();
        return products;
    }

    public async Task CreateProduct(Product productData)
    {
        await _storeDbContext.Products.AddAsync(productData);
        await _storeDbContext.SaveChangesAsync();
    }

    public async Task<Product?> UpdateProduct(Product productData)
    {
        var product = await _storeDbContext.Products.FirstOrDefaultAsync(c => c.ProductID == productData.ProductID);
        if(product == null) return null;
        product.ProductName = productData.ProductName;
        product.Price = productData.Price;
        product.Description = productData.Description;
        await _storeDbContext.SaveChangesAsync();
        return product;
    }
    public async Task<bool> IsProductExist(int ProductID)
    {
        return await _storeDbContext.Products.AnyAsync(c => c.ProductID == ProductID);
        
    }
    public async Task<Product?> GetProductByName(string ProductName)
    {
        return await _storeDbContext.Products
            .FirstOrDefaultAsync(c => c.ProductName == ProductName);
    }
    public async Task<Product?> GetProductById(int id)
    {
        var product = await _storeDbContext.Products.FirstOrDefaultAsync(c => c.ProductID == id);
        return product;
    }

    public async Task DeleteProduct(int id)
    {
        await _storeDbContext.Products.Where(c => c.ProductID == id).ExecuteDeleteAsync();
    }
}