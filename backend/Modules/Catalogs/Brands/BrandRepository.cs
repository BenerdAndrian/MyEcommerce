using System.Linq.Expressions;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class BrandRepository
    : BaseRepository<Brand>,
      IBrandRepository
{
    public BrandRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<PagedResult<BrandResponseDto>>
        GetAllBrands(QueryBrandDto dto)
    {
        IQueryable<Brand> query =
            _dbSet.Include(x=>x.Products).AsNoTracking();

        // ==========================================
        // FILTER
        // ==========================================

        query = query.ApplyFilter(
            dto.IsActive.HasValue,
            x => x.IsActive == dto.IsActive!.Value);

        // ==========================================
        // SEARCH
        // ==========================================

        if (!string.IsNullOrWhiteSpace(dto.Search))
        {
            var search = dto.Search.Trim();

            query = query.ApplyFilter(
                true,
                x =>
                    x.BrandName.Contains(search) ||
                    (x.Description != null &&
                     x.Description.Contains(search)));
        }

        // ==========================================
        // SORT
        // ==========================================

        var sortBy = dto.SortBy?
            .Trim()
            .ToUpperInvariant();

        query = query.ApplySort(
            dto.Descending,
            sortBy,
            new Dictionary<string, Expression<Func<Brand, object>>>
            {
                ["CREATEDAT"] = x => x.CreatedAt,
                ["NAME"] = x => x.BrandName,
                ["BRANDID"] = x => x.Id
            },
            x => x.Id);

        // ==========================================
        // PROJECTION + PAGINATION
        // ==========================================

        return await query
            .Select(x => new BrandResponseDto
            {
                Id = x.Id,
                Name = x.BrandName,
                Description = x.Description,
                LogoUrl = x.LogoUrl,
                WebsiteUrl = x.WebsiteUrl,
                IsActive = x.IsActive,
                // Cùng cách đếm với chi tiết thương hiệu (BrandService); trước để trống → danh sách luôn hiện 0
                ProductCount = x.Products.Count(),
                CreatedAt = x.CreatedAt,
                UpdatedAt = x.UpdatedAt
            })
            .ToPagedResultAsync(
                dto.Page,
                dto.PageSize);
    }

    public async Task<Brand?> GetBrandByIdAsync(int id)
    {
        return await _dbSet
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
    }

    public async Task<bool> BrandNameExistsAsync(
        string name,
        int? excludeBrandId = null)
    {
        name = name.Trim();

        return await _dbSet.AnyAsync(x =>
            x.BrandName == name &&
            (!excludeBrandId.HasValue ||
             x.Id != excludeBrandId.Value));
    }
}