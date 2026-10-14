using System.Linq.Expressions;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class VoucherRepository
    : BaseRepository<PromotionVoucher>,
      IVoucherRepository
{
    public VoucherRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<PromotionVoucher?> GetVoucherByIdAsync(int id)
    {
        return await _dbSet
            .Include(x => x.Promotion)
            .Include(x => x.UserVouchers)
                .ThenInclude(x => x.User)
            .FirstOrDefaultAsync(
                x => x.Id == id);
    }

    public async Task<bool> VoucherNameExistsAsync(
        string voucherName,
        int? excludeId = null)
    {
        var query = _dbSet.AsQueryable();

        if (excludeId.HasValue)
        {
            query = query.Where(
                x => x.Id != excludeId.Value);
        }

        return await query.AnyAsync(
            x => x.VoucherName == voucherName);
    }

    public async Task<bool> VoucherCodeExistsAsync(
        string voucherCode,
        int? excludeId = null)
    {
        var query = _dbSet.AsQueryable();

        if (excludeId.HasValue)
        {
            query = query.Where(
                x => x.Id != excludeId.Value);
        }

        return await query.AnyAsync(
            x => x.VoucherCode == voucherCode);
    }

    public async Task<IEnumerable<PromotionVoucher>>
        GetVoucherByPromotionIdAsync(int promotionId)
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x => x.PromotionId == promotionId)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
    }

    public async Task<int> GetAssignedCountAsync(int voucherId)
    {
        return await _dbSet
       .Where(x => x.Id == voucherId)
       .SelectMany(x => x.UserVouchers)
       .CountAsync();
    }

    public async Task<int> GetUsedCountAsync(int voucherId)
    {
        return await _dbSet.Where(x => x.Id == voucherId)
                           .SelectMany(x => x.UserVouchers)
                           .Where(x => x.IsUsed)
                           .CountAsync();
    }

    public async Task<PagedResult<VoucherResponseDto>>
     QueryVouchers(QueryVoucherDto dto)
    {
        IQueryable<PromotionVoucher> query =
            _dbSet.AsNoTracking();

        // FILTER
        query = query.ApplyFilter(dto.IsActive.HasValue, x => x.IsActive == dto.IsActive);
        query = query.ApplyFilter(dto.FromDate.HasValue, x => x.StartedAt >= dto.FromDate);
        query = query.ApplyFilter(dto.ToDate.HasValue, x => x.EndedAt <= dto.ToDate);

        // SEARCH
        var search = dto.Search?.Trim() ?? string.Empty;
        query = query.ApplyFilter(!string.IsNullOrWhiteSpace(dto.Search), (x =>
                x.VoucherCode.Contains(search) ||
                x.VoucherName.Contains(search) ||
                (x.Description != null &&
                 x.Description.Contains(search))));

        // SORT
        if (!string.IsNullOrEmpty(dto.SortBy))
        {
            string sortBy = dto.SortBy.Trim().ToUpperInvariant();
            query = query.ApplySort(
   dto.Descending,
   sortBy,
   new Dictionary<string, Expression<Func<PromotionVoucher, object>>>
   {
       ["VOUCHERNAME"] = x => x.VoucherName,
       ["VOUCHERCODE"] = x => x.VoucherCode,
       ["STARTEDAT"] = x => x.StartedAt,
       ["ENDEDAT"] = x => x.EndedAt,
       ["CREATEDAT"] = x => x.CreatedAt,
       ["USEDCOUNT"] = x => x.UsedCount,
       ["PROMOTIONVOUCHERID"] = x => x.Id
   },x=>x.Id);
        }


        // PROJECTION + PAGINATION
        return await query
            .Select(x => new VoucherResponseDto
            {
                PromotionVoucherId = x.Id,
                PromotionId = x.PromotionId,
                VoucherName = x.VoucherName,
                VoucherCode = x.VoucherCode,
                Description = x.Description,
                StartedAt = x.StartedAt,
                EndedAt = x.EndedAt,
                ValidTimeDays = x.ValidTimeDays,
                CreatedAt = x.CreatedAt,
                IsActive = x.IsActive,
                UsedCount = x.UsedCount,
                AssignedCount = x.UserVouchers.Count
            })
            .ToPagedResultAsync(
                dto.CurrentPage,
                dto.PageSize);
    }

    public async Task<List<PromotionVoucher>> GetVoucherByIdsAsync(List<int> voucherIds)
    {
        if (voucherIds.Count == 0)
            return [];

        return await _dbSet
            .Include(x => x.Promotion)
            .Where(x => voucherIds.Contains(x.Id))
            .ToListAsync();
    }
}
