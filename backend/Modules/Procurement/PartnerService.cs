using ef;
using Microsoft.EntityFrameworkCore;

// Đối tác mua hàng (nhà cung cấp / xưởng gia công) — Admin tạo sau khi đàm phán ngoài hệ thống (P1)
public interface IPartnerService
{
    Task<PagedResult<PartnerDto>> QueryAsync(PartnerQueryDto query, CancellationToken cancellationToken = default);
    Task<PartnerDto> GetAsync(int id, CancellationToken cancellationToken = default);
    Task<PartnerDto> CreateAsync(PartnerUpsertDto dto, CancellationToken cancellationToken = default);
    Task<PartnerDto> UpdateAsync(int id, PartnerUpsertDto dto, CancellationToken cancellationToken = default);
    Task SetActiveAsync(int id, bool isActive, CancellationToken cancellationToken = default);
}

public class PartnerService(StoreDbContext db) : IPartnerService
{
    public async Task<PagedResult<PartnerDto>> QueryAsync(PartnerQueryDto query, CancellationToken cancellationToken = default)
    {
        var (page, size) = ProcurementPaging.Normalize(query.CurrentPage, query.PageSize);
        var q = db.Set<Partner>().AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            q = q.Where(x => x.Code.Contains(search) || x.Name.Contains(search) || (x.TaxCode != null && x.TaxCode.Contains(search)));
        }
        if (query.Type is { } type)
            q = q.Where(x => (x.PartnerType & type) == type);
        if (query.IsActive is { } active)
            q = q.Where(x => x.IsActive == active);

        var total = await q.CountAsync(cancellationToken);
        var items = await q.OrderBy(x => x.Name).Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);

        return ProcurementPaging.Page(items.Select(ToDto).ToList(), total, page, size);
    }

    public async Task<PartnerDto> GetAsync(int id, CancellationToken cancellationToken = default) =>
        ToDto(await FindAsync(id, cancellationToken));

    public async Task<PartnerDto> CreateAsync(PartnerUpsertDto dto, CancellationToken cancellationToken = default)
    {
        var partner = new Partner { CreatedAt = DateTime.UtcNow };
        await ApplyAsync(partner, dto, cancellationToken);
        db.Set<Partner>().Add(partner);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(partner);
    }

    public async Task<PartnerDto> UpdateAsync(int id, PartnerUpsertDto dto, CancellationToken cancellationToken = default)
    {
        var partner = await FindAsync(id, cancellationToken);
        await ApplyAsync(partner, dto, cancellationToken);
        partner.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(partner);
    }

    // Không xóa đối tác (PO là lịch sử mua hàng): ngừng hợp tác = tắt, không tạo được PO mới
    public async Task SetActiveAsync(int id, bool isActive, CancellationToken cancellationToken = default)
    {
        var partner = await FindAsync(id, cancellationToken);
        partner.IsActive = isActive;
        partner.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<Partner> FindAsync(int id, CancellationToken cancellationToken) =>
        await db.Set<Partner>().FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
        ?? throw new NotFoundException("Không tìm thấy đối tác.");

    private async Task ApplyAsync(Partner partner, PartnerUpsertDto dto, CancellationToken cancellationToken)
    {
        var code = dto.Code.Trim().ToUpperInvariant();
        if (code.Length == 0 || string.IsNullOrWhiteSpace(dto.Name))
            throw new BadRequestException("Mã và tên đối tác không được để trống.");
        if (dto.PartnerType == 0 || (dto.PartnerType & ~(PartnerType.Supplier | PartnerType.Manufacturer)) != 0)
            throw new BadRequestException("Loại đối tác phải là nhà cung cấp và/hoặc xưởng gia công.");
        if (await db.Set<Partner>().AnyAsync(x => x.Code == code && x.Id != partner.Id, cancellationToken))
            throw new ConflictException("Mã đối tác đã tồn tại.");

        partner.Code = code;
        partner.Name = dto.Name.Trim();
        partner.PartnerType = dto.PartnerType;
        partner.TaxCode = Clean(dto.TaxCode);
        partner.ContactName = Clean(dto.ContactName);
        partner.Phone = Clean(dto.Phone);
        partner.Email = Clean(dto.Email);
        partner.Address = Clean(dto.Address);
        partner.PaymentTermsDays = dto.PaymentTermsDays;
        partner.BankAccount = Clean(dto.BankAccount);
        partner.Note = Clean(dto.Note);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static PartnerDto ToDto(Partner x) => new()
    {
        PartnerId = x.Id,
        Code = x.Code,
        Name = x.Name,
        PartnerType = x.PartnerType,
        TaxCode = x.TaxCode,
        ContactName = x.ContactName,
        Phone = x.Phone,
        Email = x.Email,
        Address = x.Address,
        PaymentTermsDays = x.PaymentTermsDays,
        BankAccount = x.BankAccount,
        Note = x.Note,
        IsActive = x.IsActive,
        CreatedAt = x.CreatedAt
    };
}

public static class ProcurementPaging
{
    public static (int Page, int Size) Normalize(int page, int size) =>
        (Math.Max(page, 1), size is < 1 or > 100 ? 20 : size);

    public static PagedResult<T> Page<T>(List<T> items, int total, int page, int size) where T : class => new()
    {
        Items = items,
        TotalItems = total,
        CurrentPage = page,
        PageSize = size,
        TotalPages = (int)Math.Ceiling(total / (double)size)
    };
}
