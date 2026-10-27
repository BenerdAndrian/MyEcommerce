using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

public class InvoiceIssuerProfileUpsertDto
{
    public string? SellerName { get; set; }
    public string? SellerTaxCode { get; set; }
    public string? SellerAddress { get; set; }
    public string? ProviderCode { get; set; }
    public string? TemplateCode { get; set; }
    public string? Series { get; set; }
    public InvoiceKind Kind { get; set; }
    public IssueTiming Timing { get; set; }
    public LegalEntityType EntityType { get; set; }
    public bool SellsDirectlyToConsumers { get; set; }
    public bool AnnualRevenueAtLeastOneBillion { get; set; }
    public TaxMethod TaxMethod { get; set; }
}

public class InvoiceIssuerProfileDto : InvoiceIssuerProfileUpsertDto
{
    public int ProfileId { get; set; }
    public int? StoreId { get; set; }
    public DateTime? RegimeConfirmedAt { get; set; }
    public int? RegimeConfirmedByUserId { get; set; }
    public string RegimeRuleVersion { get; set; } = "";
    // Kết quả bảng luật hiện hành cho diện này (để màn hình chỉ cho chọn phương án hợp lệ)
    public InvoiceKind? RequiredKind { get; set; }
    public List<IssueTiming> AllowedTimings { get; set; } = [];
    public string RegimeBasis { get; set; } = "";
}

// Hồ sơ áp cho một đơn: cửa hàng ghi đè (ký hiệu, loại, cách lập, nhà cung cấp) trên nền hồ sơ mặc định
public sealed record ResolvedIssuer(
    int? ProfileId, string? SellerName, string? SellerTaxCode, string? SellerAddress, string? ProviderCode,
    string? TemplateCode, string? Series, InvoiceKind Kind, IssueTiming Timing, bool RegimeConfirmed, string RegimeRuleVersion);

public interface IInvoiceIssuerProfileService
{
    Task<List<InvoiceIssuerProfileDto>> GetAllAsync(CancellationToken ct = default);
    // storeId null = hồ sơ mặc định của shop
    Task<InvoiceIssuerProfileDto> UpsertAsync(int? storeId, InvoiceIssuerProfileUpsertDto dto, CancellationToken ct = default);
    // Kế toán xác nhận diện pháp lý của hồ sơ (sửa diện sau đó → phải xác nhận lại)
    Task<InvoiceIssuerProfileDto> ConfirmRegimeAsync(int profileId, CancellationToken ct = default);
    Task<ResolvedIssuer> ResolveAsync(int? storeId, CancellationToken ct = default);
}

public class InvoiceIssuerProfileService(StoreDbContext db, ICurrentUserService currentUser, TimeProvider timeProvider) : IInvoiceIssuerProfileService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    // Chưa có hồ sơ nào: hành vi trước I2 (hóa đơn thường, lập khi giao) — nhà cung cấp thật vẫn chặn vì chưa xác nhận diện
    private static readonly ResolvedIssuer Implicit =
        new(null, null, null, null, null, null, null, InvoiceKind.Standard, IssueTiming.OnDelivery, false, "");

    public async Task<List<InvoiceIssuerProfileDto>> GetAllAsync(CancellationToken ct = default) =>
        (await db.Set<InvoiceIssuerProfile>().AsNoTracking().OrderBy(x => x.StoreId).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<InvoiceIssuerProfileDto> UpsertAsync(int? storeId, InvoiceIssuerProfileUpsertDto dto, CancellationToken ct = default)
    {
        if (storeId is { } id && !await db.Set<Store>().AnyAsync(x => x.Id == id, ct))
            throw new NotFoundException("Không tìm thấy cửa hàng.");
        if (!Enum.IsDefined(dto.Kind) || !Enum.IsDefined(dto.Timing) || !Enum.IsDefined(dto.EntityType) || !Enum.IsDefined(dto.TaxMethod))
            throw new BadRequestException("Loại hóa đơn / cách lập / diện pháp lý không hợp lệ.");
        var regime = new InvoiceRegime(dto.EntityType, dto.SellsDirectlyToConsumers, dto.AnnualRevenueAtLeastOneBillion, dto.TaxMethod);
        var decision = InvoiceRegimeRules.EnsureAllowed(regime, forStore: storeId != null, dto.Kind, dto.Timing, Now);
        var taxCode = Clean(dto.SellerTaxCode)?.Replace(" ", "");
        if (taxCode != null && !InvoiceBuyerRules.IsCompanyTaxCode(taxCode) &&
            !(dto.EntityType == LegalEntityType.HouseholdBusiness && InvoiceBuyerRules.IsPersonalTaxCode(taxCode)))
            throw new BadRequestException("Mã số thuế người bán không hợp lệ (10 số, 10 số-3 số; hộ kinh doanh: 10 hoặc 12 số).");
        if (storeId == null && (Clean(dto.SellerName) == null || taxCode == null))
            throw new BadRequestException("Hồ sơ mặc định cần tên và mã số thuế người bán.");

        var profile = await db.Set<InvoiceIssuerProfile>().SingleOrDefaultAsync(x => x.StoreId == storeId, ct);
        var now = Now;
        if (profile == null)
        {
            profile = new InvoiceIssuerProfile { StoreId = storeId, CreatedAt = now };
            db.Add(profile);
        }
        // Đổi diện pháp lý → kế toán phải xác nhận lại
        if (profile.EntityType != dto.EntityType || profile.SellsDirectlyToConsumers != dto.SellsDirectlyToConsumers ||
            profile.AnnualRevenueAtLeastOneBillion != dto.AnnualRevenueAtLeastOneBillion || profile.TaxMethod != dto.TaxMethod)
            (profile.RegimeConfirmedAt, profile.RegimeConfirmedByUserId) = (null, null);

        profile.SellerName = Limit(Clean(dto.SellerName), 200, "Tên người bán");
        profile.SellerTaxCode = taxCode;
        profile.SellerAddress = Limit(Clean(dto.SellerAddress), 500, "Địa chỉ người bán");
        profile.ProviderCode = Limit(Clean(dto.ProviderCode), 30, "Nhà cung cấp");
        profile.TemplateCode = Limit(Clean(dto.TemplateCode), 20, "Mẫu số");
        profile.Series = Limit(Clean(dto.Series), 20, "Ký hiệu");
        (profile.Kind, profile.Timing) = (dto.Kind, dto.Timing);
        (profile.EntityType, profile.SellsDirectlyToConsumers, profile.AnnualRevenueAtLeastOneBillion, profile.TaxMethod) =
            (dto.EntityType, dto.SellsDirectlyToConsumers, dto.AnnualRevenueAtLeastOneBillion, dto.TaxMethod);
        profile.RegimeRuleVersion = decision.RuleVersion;
        profile.UpdatedAt = now;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            throw new ConflictException("Hồ sơ phát hành vừa được tạo ở nơi khác, vui lòng tải lại.");
        }
        return ToDto(profile);
    }

    public async Task<InvoiceIssuerProfileDto> ConfirmRegimeAsync(int profileId, CancellationToken ct = default)
    {
        var profile = await db.Set<InvoiceIssuerProfile>().SingleOrDefaultAsync(x => x.Id == profileId, ct)
            ?? throw new NotFoundException("Không tìm thấy hồ sơ phát hành.");
        (profile.RegimeConfirmedAt, profile.RegimeConfirmedByUserId, profile.UpdatedAt) = (Now, currentUser.UserId, Now);
        await db.SaveChangesAsync(ct);
        return ToDto(profile);
    }

    public async Task<ResolvedIssuer> ResolveAsync(int? storeId, CancellationToken ct = default)
    {
        var profiles = await db.Set<InvoiceIssuerProfile>().AsNoTracking()
            .Where(x => x.StoreId == null || (storeId != null && x.StoreId == storeId)).ToListAsync(ct);
        var shop = profiles.FirstOrDefault(x => x.StoreId == null);
        var store = profiles.FirstOrDefault(x => x.StoreId != null);
        if (shop == null && store == null)
            return Implicit;

        var own = store ?? shop!;
        return new ResolvedIssuer(
            own.Id,
            store?.SellerName ?? shop?.SellerName,
            store?.SellerTaxCode ?? shop?.SellerTaxCode,
            store?.SellerAddress ?? shop?.SellerAddress,
            own.ProviderCode ?? shop?.ProviderCode,
            own.TemplateCode ?? shop?.TemplateCode,
            own.Series ?? shop?.Series,
            own.Kind,
            own.Timing,
            own.RegimeConfirmedAt != null,
            own.RegimeRuleVersion);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Limit(string? value, int max, string field) =>
        value?.Length > max ? throw new BadRequestException($"{field} tối đa {max} ký tự.") : value;

    private InvoiceIssuerProfileDto ToDto(InvoiceIssuerProfile x)
    {
        var decision = InvoiceRegimeRules.Evaluate(
            new InvoiceRegime(x.EntityType, x.SellsDirectlyToConsumers, x.AnnualRevenueAtLeastOneBillion, x.TaxMethod), x.StoreId != null, Now);
        return new InvoiceIssuerProfileDto
        {
            ProfileId = x.Id,
            StoreId = x.StoreId,
            SellerName = x.SellerName,
            SellerTaxCode = x.SellerTaxCode,
            SellerAddress = x.SellerAddress,
            ProviderCode = x.ProviderCode,
            TemplateCode = x.TemplateCode,
            Series = x.Series,
            Kind = x.Kind,
            Timing = x.Timing,
            EntityType = x.EntityType,
            SellsDirectlyToConsumers = x.SellsDirectlyToConsumers,
            AnnualRevenueAtLeastOneBillion = x.AnnualRevenueAtLeastOneBillion,
            TaxMethod = x.TaxMethod,
            RegimeConfirmedAt = x.RegimeConfirmedAt,
            RegimeConfirmedByUserId = x.RegimeConfirmedByUserId,
            RegimeRuleVersion = x.RegimeRuleVersion,
            RequiredKind = decision.RequiredKind,
            AllowedTimings = decision.AllowedTimings.OrderBy(t => t).ToList(),
            RegimeBasis = decision.Basis
        };
    }
}

// Kế toán (hiện = Admin) cấu hình hồ sơ phát hành
[ApiController]
[Authorize(Roles = "Admin")]
public class InvoiceIssuerProfileController(IInvoiceIssuerProfileService profiles) : ControllerBase
{
    [HttpGet("api/admin/invoice-issuers")]
    public async Task<IActionResult> GetAll(CancellationToken ct) => Ok(await profiles.GetAllAsync(ct));

    [HttpPut("api/admin/invoice-issuers/default")]
    public async Task<IActionResult> UpsertDefault(InvoiceIssuerProfileUpsertDto dto, CancellationToken ct) => Ok(await profiles.UpsertAsync(null, dto, ct));

    [HttpPut("api/admin/invoice-issuers/stores/{storeId:int}")]
    public async Task<IActionResult> UpsertStore(int storeId, InvoiceIssuerProfileUpsertDto dto, CancellationToken ct) => Ok(await profiles.UpsertAsync(storeId, dto, ct));

    [HttpPost("api/admin/invoice-issuers/{profileId:int}/confirm-regime")]
    public async Task<IActionResult> Confirm(int profileId, CancellationToken ct) => Ok(await profiles.ConfirmRegimeAsync(profileId, ct));
}
