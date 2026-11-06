using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ProductRepository
    : BaseRepository<Product>,
      IProductRepository
{
    public ProductRepository(StoreDbContext context)
       : base(context)
    {
    }

    public async Task<Product?> GetProductByIdAsync(int productId)
    {
        return await _dbSet.Include(x => x.ProductVariants).FirstOrDefaultAsync(x => x.Id == productId);
    }

    public Task<bool> HasStockAsync(int productId) =>
        _storeDbContext.Set<Stock>().AnyAsync(x => x.ProductVariants.ProductID == productId && (x.OnHand != 0 || x.ReservedQuantity != 0));

    public async Task<Product?> GetByNameAsync(string productName)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x =>
                x.ProductName == productName);
    }

    // Xóa sản phẩm: variant (+ ProductVariantValue), option + option value phải được track thì EF mới xóa kèm
    // (ClientCascade; variant mặc định luôn có từ s15d). Lịch sử (đơn/tồn/giỏ...) không nạp → FK vẫn chặn → 409.
    public async Task<Product?> GetForDeletionAsync(int productId)
    {
        var product = await _dbSet
            .Include(x => x.ProductVariants)
                .ThenInclude(x => x.ProductVariantValues)
            .FirstOrDefaultAsync(x => x.Id == productId);
        if (product != null)
        {
            await _storeDbContext.Set<ProductOptions>()
                .Include(x => x.OptionValues)
                .Where(x => x.ProductID == productId)
                .LoadAsync();
        }
        return product;
    }

    // Xóa variant (kéo theo ProductVariantValue) trước, rồi sản phẩm (kéo theo option → option value): ngược thứ tự
    // thì EF cắt quan hệ OptionValue → ProductVariantValue còn sống và ném lỗi thay vì để DB chặn (409)
    public void DeleteWithVariants(Product product)
    {
        _storeDbContext.RemoveRange(product.ProductVariants);
        _dbSet.Remove(product);
    }

    public async Task<bool> ExistsAsync(int productId)
    {
        return await _dbSet
            .AnyAsync(x =>
                x.Id == productId);
    }

    // Bước 1 của danh sách sản phẩm: lọc + sắp + phân trang trong SQL, chỉ trả Id của trang.
    // Giá so sánh/sắp qua (double): SQLite (test) không so sánh/aggregate được decimal; SQL Server dùng CAST float,
    // đủ chính xác cho giá VND. Giá hiển thị vẫn tính bằng decimal ở bước 2.
    public async Task<PagedResult<ProductPageRow>> QueryProductPageAsync(ProductQueryDto request, bool sellableOnly)
    {
        var query = _dbSet.AsNoTracking()
            .ApplyFilter(sellableOnly, x => x.IsActive && x.ProductType == ProductType.Regular) // = ProductAvailability.IsSaleType
            .ApplyFilter(!sellableOnly && request.IsActive != null, x => x.IsActive == request.IsActive)
            .ApplyFilter(!sellableOnly && request.ProductType != null, x => x.ProductType == request.ProductType)
            .ApplyFilter(request.CategoryId != null, x => x.CategoryID == request.CategoryId)
            .ApplyFilter(request.BrandId != null, x => x.BrandId == request.BrandId)
            .ApplyFilter(request.TagId != null, x => x.ProductTags.Any(t => t.TagId == request.TagId));

        var search = request.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
            query = query.Where(x => x.ProductName.Contains(search));

        if (request.MinPrice != null || request.MaxPrice != null)
        {
            var min = (double?)request.MinPrice;
            var max = (double?)request.MaxPrice;
            query = query.Where(x => x.ProductVariants.Any(v =>
                (!sellableOnly || v.IsActive) &&
                (min == null || (double)v.Price >= min) &&
                (max == null || (double)v.Price <= max)));
        }

        if (request.InStock == true)
            query = query.Where(x => x.ProductVariants.Any(v =>
                (!sellableOnly || v.IsActive) && v.Stock.Any(st => st.OnHand - st.ReservedQuantity > 0)));

        var rows = query.Select(x => new ProductPageRow
        {
            Id = x.Id,
            Name = x.ProductName,
            Sold = x.ProductVariants.Sum(v => (int?)v.SoldQuantity) ?? 0,
            LowestPrice = x.ProductVariants.Where(v => !sellableOnly || v.IsActive).Min(v => (double?)v.Price)
        });

        var sort = request.SortBy?.Trim().ToLowerInvariant();
        rows = (sort, request.Descending) switch
        {
            ("price", false) => rows.OrderBy(x => x.LowestPrice == null).ThenBy(x => x.LowestPrice).ThenBy(x => x.Id),
            ("price", true) => rows.OrderBy(x => x.LowestPrice == null).ThenByDescending(x => x.LowestPrice).ThenBy(x => x.Id),
            ("sold", false) => rows.OrderBy(x => x.Sold).ThenBy(x => x.Id),
            ("sold", true) => rows.OrderByDescending(x => x.Sold).ThenByDescending(x => x.Id),
            ("name", false) => rows.OrderBy(x => x.Name).ThenBy(x => x.Id),
            ("name", true) => rows.OrderByDescending(x => x.Name).ThenBy(x => x.Id),
            (_, false) when sort == "newest" => rows.OrderBy(x => x.Id),
            _ => rows.OrderByDescending(x => x.Id)
        };

        return await rows.ToPagedResultAsync(request.CurrentPage, request.PageSize);
    }

    // Bước 2: dữ liệu hiển thị của đúng các sản phẩm trong trang (ảnh, variant, tồn kho)
    public async Task<List<Product>> GetForListingAsync(IReadOnlyCollection<int> productIds)
    {
        return await _dbSet.AsNoTracking()
            .Where(x => productIds.Contains(x.Id))
            .Include(x => x.ProductImages)
            .Include(x => x.ProductVariants)
                .ThenInclude(x => x.Stock)
            .AsSplitQuery()
            .ToListAsync();
    }
}

// Một dòng trang danh sách sản phẩm (chỉ cột để sắp xếp); dữ liệu hiển thị nạp riêng
public class ProductPageRow
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public int Sold { get; set; }
    public double? LowestPrice { get; set; }
}
