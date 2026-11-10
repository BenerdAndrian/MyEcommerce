using System.Text.Json;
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

public class InvoiceIssuerRevisionDto
{
    public int RevisionId { get; set; }
    public InvoiceIssuerProfileUpsertDto Proposed { get; set; } = new();
    public List<string> Problems { get; set; } = [];
    public InvoiceIssuerRevisionStatus Status { get; set; }
    public int ProposedByUserId { get; set; }
    // Tên đăng nhập kèm id (null = người dùng không còn → màn hình hiện #id)
    public string? ProposedByUserName { get; set; }
    public DateTime ProposedAt { get; set; }
    public int? DecidedByUserId { get; set; }
    public string? DecidedByUserName { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
}

public class InvoiceIssuerProfileDto : InvoiceIssuerProfileUpsertDto
{
    public int ProfileId { get; set; }
    public int? StoreId { get; set; }
    // E6c: thời điểm / người (kế toán) duyệt hồ sơ đang dùng
    public DateTime? RegimeConfirmedAt { get; set; }
    public int? RegimeConfirmedByUserId { get; set; }
    public string? RegimeConfirmedByUserName { get; set; }
    public int? UpdatedByUserId { get; set; }
    public string? UpdatedByUserName { get; set; }
    public string RegimeRuleVersion { get; set; } = "";
    // Kết quả bảng luật hiện hành cho diện này (để màn hình chỉ cho chọn phương án hợp lệ)
    public InvoiceKind? RequiredKind { get; set; }
    public List<IssueTiming> AllowedTimings { get; set; } = [];
    public string RegimeBasis { get; set; } = "";
    // E6b: lỗi kiểm tự động trên giá trị hiệu lực (cửa hàng bỏ trống = theo hồ sơ mặc định); còn lỗi → không duyệt / không phát hành thật
    public List<string> Problems { get; set; } = [];
    public bool HasTaxAuthorityAcceptance { get; set; }
    // E6d: bản sửa đang chờ kế toán duyệt (hồ sơ đã duyệt bị khóa)
    public InvoiceIssuerRevisionDto? PendingRevision { get; set; }
}

public class InvoiceIssuerDecisionDto
{
    public string? Note { get; set; }
}

// Hồ sơ áp cho một đơn: cửa hàng ghi đè (ký hiệu, loại, cách lập, nhà cung cấp) trên nền hồ sơ mặc định.
// Problems: lỗi kiểm E6b trên giá trị hiệu lực tại thời điểm hỏi (vd. hết năm → ký hiệu năm cũ) → nhà cung cấp thật không phát hành.
public sealed record ResolvedIssuer(
    int? ProfileId, string? SellerName, string? SellerTaxCode, string? SellerAddress, string? ProviderCode,
    string? TemplateCode, string? Series, InvoiceKind Kind, IssueTiming Timing, bool RegimeConfirmed, string RegimeRuleVersion,
    IReadOnlyList<string>? Problems = null);

public interface IInvoiceIssuerProfileService
{
    Task<List<InvoiceIssuerProfileDto>> GetAllAsync(CancellationToken ct = default);
    // storeId null = hồ sơ mặc định của shop. Hồ sơ chưa duyệt: sửa trực tiếp; đã duyệt: tạo bản đề xuất chờ kế toán (E6d)
    Task<InvoiceIssuerProfileDto> UpsertAsync(int? storeId, InvoiceIssuerProfileUpsertDto dto, CancellationToken ct = default);
    // E6c: kế toán (role Accountant, khác người khai / đề xuất) duyệt hồ sơ hoặc bản đề xuất đang chờ
    Task<InvoiceIssuerProfileDto> ApproveAsync(int profileId, InvoiceIssuerDecisionDto dto, CancellationToken ct = default);
    Task<InvoiceIssuerProfileDto> RejectRevisionAsync(int profileId, InvoiceIssuerDecisionDto dto, CancellationToken ct = default);
    Task<List<InvoiceIssuerRevisionDto>> GetRevisionsAsync(int profileId, CancellationToken ct = default);
    Task<ResolvedIssuer> ResolveAsync(int? storeId, CancellationToken ct = default);
}

public class InvoiceIssuerProfileService(StoreDbContext db, ICurrentUserService currentUser, TimeProvider timeProvider, IUserNameLookup userNames,
    IStoreDirectory stores) : IInvoiceIssuerProfileService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Chưa có hồ sơ nào: hành vi trước I2 (hóa đơn thường, lập khi giao) — nhà cung cấp thật vẫn chặn vì chưa duyệt
    private static readonly ResolvedIssuer Implicit =
        new(null, null, null, null, null, null, null, InvoiceKind.Standard, IssueTiming.OnDelivery, false, "");

    public async Task<List<InvoiceIssuerProfileDto>> GetAllAsync(CancellationToken ct = default)
    {
        var profiles = await db.Set<InvoiceIssuerProfile>().AsNoTracking().OrderBy(x => x.StoreId).ToListAsync(ct);
        var result = new List<InvoiceIssuerProfileDto>();
        foreach (var profile in profiles)
            result.Add(await ToDtoAsync(profile, profiles.FirstOrDefault(x => x.StoreId == null), ct));
        return result;
    }

    public async Task<InvoiceIssuerProfileDto> UpsertAsync(int? storeId, InvoiceIssuerProfileUpsertDto dto, CancellationToken ct = default)
    {
        if (storeId is { } id && !await stores.ExistsAsync(id, activeOnly: false, ct))
            throw new NotFoundException("Không tìm thấy cửa hàng.");
        var normalized = Normalize(dto);
        var decision = Validate(storeId, normalized);

        var profile = await db.Set<InvoiceIssuerProfile>().SingleOrDefaultAsync(x => x.StoreId == storeId, ct);
        var now = Now;
        if (profile?.RegimeConfirmedAt != null)
        {
            // ⚙️ E6d: đã duyệt → khóa; thay đổi thành bản đề xuất (bản cũ đang chờ bị thay thế), hồ sơ đang dùng giữ nguyên
            var shop = profile.StoreId == null ? null : await db.Set<InvoiceIssuerProfile>().AsNoTracking().SingleOrDefaultAsync(x => x.StoreId == null, ct);
            await db.Set<InvoiceIssuerProfileRevision>().Where(x => x.ProfileId == profile.Id && x.Status == InvoiceIssuerRevisionStatus.Pending)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, InvoiceIssuerRevisionStatus.Superseded).SetProperty(x => x.DecidedAt, now), ct);
            db.Add(new InvoiceIssuerProfileRevision
            {
                ProfileId = profile.Id, ProposedJson = JsonSerializer.Serialize(normalized, Json),
                Problems = Join(ProblemsFor(storeId, normalized, shop, now)), Status = InvoiceIssuerRevisionStatus.Pending,
                ProposedByUserId = currentUser.UserId, ProposedAt = now
            });
            await db.SaveChangesAsync(ct);
            return await ToDtoAsync(profile, shop, ct);
        }

        if (profile == null)
        {
            profile = new InvoiceIssuerProfile { StoreId = storeId, CreatedAt = now };
            db.Add(profile);
        }
        Apply(profile, normalized, decision.RuleVersion);
        (profile.UpdatedAt, profile.UpdatedByUserId) = (now, currentUser.UserId);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            throw new ConflictException("Hồ sơ phát hành vừa được tạo ở nơi khác, vui lòng tải lại.");
        }
        return await ToDtoAsync(profile, null, ct);
    }

    public async Task<InvoiceIssuerProfileDto> ApproveAsync(int profileId, InvoiceIssuerDecisionDto dto, CancellationToken ct = default)
    {
        EnsureAccountant();
        var note = Note(dto.Note);
        var profile = await db.Set<InvoiceIssuerProfile>().SingleOrDefaultAsync(x => x.Id == profileId, ct)
                      ?? throw new NotFoundException("Không tìm thấy hồ sơ phát hành.");
        var shop = profile.StoreId == null ? null : await db.Set<InvoiceIssuerProfile>().AsNoTracking().SingleOrDefaultAsync(x => x.StoreId == null, ct);
        var revision = await db.Set<InvoiceIssuerProfileRevision>()
            .SingleOrDefaultAsync(x => x.ProfileId == profileId && x.Status == InvoiceIssuerRevisionStatus.Pending, ct);
        var now = Now;
        int? declaredBy;
        if (revision != null)
        {
            var proposed = JsonSerializer.Deserialize<InvoiceIssuerProfileUpsertDto>(revision.ProposedJson, Json)!;
            var decision = Validate(profile.StoreId, proposed);
            EnsureNoProblems(ProblemsFor(profile.StoreId, proposed, shop, now));
            declaredBy = revision.ProposedByUserId;
            EnsureNotDeclarer(declaredBy);
            Apply(profile, proposed, decision.RuleVersion);
            (revision.Status, revision.DecidedByUserId, revision.DecidedAt, revision.DecisionNote) =
                (InvoiceIssuerRevisionStatus.Approved, currentUser.UserId, now, note);
            profile.UpdatedByUserId = declaredBy;
        }
        else
        {
            if (profile.RegimeConfirmedAt != null)
                throw new ConflictException("Hồ sơ đã được duyệt; không có bản sửa nào đang chờ.");
            EnsureNotDeclarer(profile.UpdatedByUserId);
            EnsureNoProblems(ProblemsFor(profile.StoreId, Snapshot(profile), shop, now));
        }
        // E6a: phải có thông báo chấp nhận đăng ký sử dụng hóa đơn điện tử (của hồ sơ này hoặc hồ sơ mặc định — cùng người bán)
        if (!await HasAcceptanceAsync(profile.Id, shop?.Id, ct))
            throw new BadRequestException("Cần tải lên thông báo chấp nhận đăng ký sử dụng hóa đơn điện tử của cơ quan thuế (mẫu 01/TB-ĐKĐT) trước khi duyệt.");
        (profile.RegimeConfirmedAt, profile.RegimeConfirmedByUserId, profile.UpdatedAt) = (now, currentUser.UserId, now);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(profile, shop, ct);
    }

    public async Task<InvoiceIssuerProfileDto> RejectRevisionAsync(int profileId, InvoiceIssuerDecisionDto dto, CancellationToken ct = default)
    {
        EnsureAccountant();
        var note = Note(dto.Note) ?? throw new BadRequestException("Nhập lý do từ chối bản sửa.");
        var revision = await db.Set<InvoiceIssuerProfileRevision>()
                           .SingleOrDefaultAsync(x => x.ProfileId == profileId && x.Status == InvoiceIssuerRevisionStatus.Pending, ct)
                       ?? throw new NotFoundException("Không có bản sửa nào đang chờ duyệt.");
        (revision.Status, revision.DecidedByUserId, revision.DecidedAt, revision.DecisionNote) =
            (InvoiceIssuerRevisionStatus.Rejected, currentUser.UserId, Now, note);
        await db.SaveChangesAsync(ct);
        var profile = await db.Set<InvoiceIssuerProfile>().AsNoTracking().SingleAsync(x => x.Id == profileId, ct);
        return await ToDtoAsync(profile, null, ct);
    }

    public async Task<List<InvoiceIssuerRevisionDto>> GetRevisionsAsync(int profileId, CancellationToken ct = default)
    {
        var revisions = await db.Set<InvoiceIssuerProfileRevision>().AsNoTracking().Where(x => x.ProfileId == profileId)
            .OrderByDescending(x => x.ProposedAt).Take(100).ToListAsync(ct);
        var names = await userNames.GetNamesAsync(revisions.SelectMany(x => new[] { (int?)x.ProposedByUserId, x.DecidedByUserId }), ct);
        return revisions.Select(x => ToRevisionDto(x, names)).ToList();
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
            own.RegimeRuleVersion,
            ProblemsFor(own.StoreId, Snapshot(own), own.StoreId == null ? null : shop, Now));
    }

    // Kiểm hình dạng + bảng luật (400) — không phụ thuộc trạng thái duyệt
    private InvoiceRegimeDecision Validate(int? storeId, InvoiceIssuerProfileUpsertDto dto)
    {
        if (!Enum.IsDefined(dto.Kind) || !Enum.IsDefined(dto.Timing) || !Enum.IsDefined(dto.EntityType) || !Enum.IsDefined(dto.TaxMethod))
            throw new BadRequestException("Loại hóa đơn / cách lập / diện pháp lý không hợp lệ.");
        var regime = new InvoiceRegime(dto.EntityType, dto.SellsDirectlyToConsumers, dto.AnnualRevenueAtLeastOneBillion, dto.TaxMethod);
        var decision = InvoiceRegimeRules.EnsureAllowed(regime, forStore: storeId != null, dto.Kind, dto.Timing, Now);
        if (dto.SellerTaxCode != null && !InvoiceBuyerRules.IsCompanyTaxCode(dto.SellerTaxCode) &&
            !(dto.EntityType == LegalEntityType.HouseholdBusiness && InvoiceBuyerRules.IsPersonalTaxCode(dto.SellerTaxCode)))
            throw new BadRequestException("Mã số thuế người bán không hợp lệ (10 số, 10 số-3 số; hộ kinh doanh: 10 hoặc 12 số).");
        if (storeId == null && (dto.SellerName == null || dto.SellerTaxCode == null))
            throw new BadRequestException("Hồ sơ mặc định cần tên và mã số thuế người bán.");
        return decision;
    }

    // E6b trên giá trị hiệu lực: cửa hàng bỏ trống mẫu số / ký hiệu / MST → theo hồ sơ mặc định
    private static List<string> ProblemsFor(int? storeId, InvoiceIssuerProfileUpsertDto own, InvoiceIssuerProfile? shop, DateTime now) =>
        InvoiceSeriesRules.Problems(own.TemplateCode ?? shop?.TemplateCode, own.Series ?? shop?.Series, own.Kind, own.TaxMethod,
            own.SellerTaxCode ?? shop?.SellerTaxCode, own.EntityType, forStore: storeId != null && (own.Series ?? shop?.Series) == null, now);

    private static InvoiceIssuerProfileUpsertDto Normalize(InvoiceIssuerProfileUpsertDto dto) => new()
    {
        SellerName = Limit(Clean(dto.SellerName), 200, "Tên người bán"),
        SellerTaxCode = Clean(dto.SellerTaxCode)?.Replace(" ", ""),
        SellerAddress = Limit(Clean(dto.SellerAddress), 500, "Địa chỉ người bán"),
        ProviderCode = Limit(Clean(dto.ProviderCode), 30, "Nhà cung cấp"),
        TemplateCode = Limit(Clean(dto.TemplateCode), 20, "Mẫu số"),
        Series = Limit(Clean(dto.Series)?.ToUpperInvariant(), 20, "Ký hiệu"),
        Kind = dto.Kind, Timing = dto.Timing, EntityType = dto.EntityType, SellsDirectlyToConsumers = dto.SellsDirectlyToConsumers,
        AnnualRevenueAtLeastOneBillion = dto.AnnualRevenueAtLeastOneBillion, TaxMethod = dto.TaxMethod
    };

    private static void Apply(InvoiceIssuerProfile profile, InvoiceIssuerProfileUpsertDto dto, string ruleVersion)
    {
        // Hồ sơ chưa duyệt đổi diện pháp lý → bỏ mọi xác nhận cũ (luôn chưa duyệt ở đây; giữ để dữ liệu cũ đúng nghĩa)
        if (profile.EntityType != dto.EntityType || profile.SellsDirectlyToConsumers != dto.SellsDirectlyToConsumers ||
            profile.AnnualRevenueAtLeastOneBillion != dto.AnnualRevenueAtLeastOneBillion || profile.TaxMethod != dto.TaxMethod)
            (profile.RevenueAlertYear, profile.RevenueAlertLevel) = (null, 0);
        (profile.SellerName, profile.SellerTaxCode, profile.SellerAddress) = (dto.SellerName, dto.SellerTaxCode, dto.SellerAddress);
        (profile.ProviderCode, profile.TemplateCode, profile.Series) = (dto.ProviderCode, dto.TemplateCode, dto.Series);
        (profile.Kind, profile.Timing) = (dto.Kind, dto.Timing);
        (profile.EntityType, profile.SellsDirectlyToConsumers, profile.AnnualRevenueAtLeastOneBillion, profile.TaxMethod) =
            (dto.EntityType, dto.SellsDirectlyToConsumers, dto.AnnualRevenueAtLeastOneBillion, dto.TaxMethod);
        profile.RegimeRuleVersion = ruleVersion;
    }

    private static InvoiceIssuerProfileUpsertDto Snapshot(InvoiceIssuerProfile x) => new()
    {
        SellerName = x.SellerName, SellerTaxCode = x.SellerTaxCode, SellerAddress = x.SellerAddress, ProviderCode = x.ProviderCode,
        TemplateCode = x.TemplateCode, Series = x.Series, Kind = x.Kind, Timing = x.Timing, EntityType = x.EntityType,
        SellsDirectlyToConsumers = x.SellsDirectlyToConsumers, AnnualRevenueAtLeastOneBillion = x.AnnualRevenueAtLeastOneBillion, TaxMethod = x.TaxMethod
    };

    private void EnsureAccountant()
    {
        if (!currentUser.IsInRole(InvoiceSeriesRules.AccountantRole))
            throw new ForbiddenException("Chỉ kế toán (vai trò Accountant) duyệt hồ sơ hóa đơn.");
    }

    // E6c: người duyệt khác người khai / đề xuất
    private void EnsureNotDeclarer(int? declaredBy)
    {
        if (declaredBy == currentUser.UserId)
            throw new ForbiddenException("Người duyệt phải khác người khai hồ sơ.");
    }

    private static void EnsureNoProblems(List<string> problems)
    {
        if (problems.Count > 0)
            throw new BadRequestException("Hồ sơ còn lỗi: " + string.Join(" ", problems));
    }

    private Task<bool> HasAcceptanceAsync(int profileId, int? shopProfileId, CancellationToken ct) =>
        db.Set<InvoiceIssuerDocument>().AnyAsync(x => (x.ProfileId == profileId || x.ProfileId == shopProfileId)
                                                      && x.Kind == InvoiceIssuerDocumentKind.TaxAuthorityAcceptance && x.RemovedAt == null, ct);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Limit(string? value, int max, string field) =>
        value?.Length > max ? throw new BadRequestException($"{field} tối đa {max} ký tự.") : value;

    private static string? Note(string? note)
    {
        var value = Clean(note);
        return value?.Length > 500 ? throw new BadRequestException("Ghi chú tối đa 500 ký tự.") : value;
    }

    private static string? Join(List<string> problems) => problems.Count == 0 ? null : string.Join("\n", problems);

    private static InvoiceIssuerRevisionDto ToRevisionDto(InvoiceIssuerProfileRevision x, IReadOnlyDictionary<int, string> names) => new()
    {
        RevisionId = x.Id, Proposed = JsonSerializer.Deserialize<InvoiceIssuerProfileUpsertDto>(x.ProposedJson, Json)!,
        Problems = x.Problems?.Split('\n').ToList() ?? [], Status = x.Status, ProposedByUserId = x.ProposedByUserId,
        ProposedByUserName = names.NameOf(x.ProposedByUserId), ProposedAt = x.ProposedAt,
        DecidedByUserId = x.DecidedByUserId, DecidedByUserName = names.NameOf(x.DecidedByUserId), DecidedAt = x.DecidedAt, DecisionNote = x.DecisionNote
    };

    private async Task<InvoiceIssuerProfileDto> ToDtoAsync(InvoiceIssuerProfile x, InvoiceIssuerProfile? shop, CancellationToken ct)
    {
        if (x.StoreId != null && shop == null)
            shop = await db.Set<InvoiceIssuerProfile>().AsNoTracking().SingleOrDefaultAsync(p => p.StoreId == null, ct);
        var decision = InvoiceRegimeRules.Evaluate(
            new InvoiceRegime(x.EntityType, x.SellsDirectlyToConsumers, x.AnnualRevenueAtLeastOneBillion, x.TaxMethod), x.StoreId != null, Now);
        var pending = await db.Set<InvoiceIssuerProfileRevision>().AsNoTracking()
            .SingleOrDefaultAsync(r => r.ProfileId == x.Id && r.Status == InvoiceIssuerRevisionStatus.Pending, ct);
        var names = await userNames.GetNamesAsync([x.RegimeConfirmedByUserId, x.UpdatedByUserId, pending?.ProposedByUserId, pending?.DecidedByUserId], ct);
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
            RegimeConfirmedByUserName = names.NameOf(x.RegimeConfirmedByUserId),
            UpdatedByUserId = x.UpdatedByUserId,
            UpdatedByUserName = names.NameOf(x.UpdatedByUserId),
            RegimeRuleVersion = x.RegimeRuleVersion,
            RequiredKind = decision.RequiredKind,
            AllowedTimings = decision.AllowedTimings.OrderBy(t => t).ToList(),
            RegimeBasis = decision.Basis,
            Problems = ProblemsFor(x.StoreId, Snapshot(x), shop, Now),
            HasTaxAuthorityAcceptance = await HasAcceptanceAsync(x.Id, shop?.Id, ct),
            PendingRevision = pending == null ? null : ToRevisionDto(pending, names)
        };
    }
}

// Admin khai hồ sơ (người khai); kế toán (Accountant) xem, duyệt / từ chối — khác người khai (E6c)
[ApiController]
[Authorize(Roles = "Admin," + InvoiceSeriesRules.AccountantRole)]
public class InvoiceIssuerProfileController(IInvoiceIssuerProfileService profiles) : ControllerBase
{
    [HttpGet("api/admin/invoice-issuers")]
    [ProducesResponseType<List<InvoiceIssuerProfileDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken ct) => Ok(await profiles.GetAllAsync(ct));

    [Authorize(Roles = "Admin")]
    [HttpPut("api/admin/invoice-issuers/default")]
    [ProducesResponseType<InvoiceIssuerProfileDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpsertDefault(InvoiceIssuerProfileUpsertDto dto, CancellationToken ct) => Ok(await profiles.UpsertAsync(null, dto, ct));

    [Authorize(Roles = "Admin")]
    [HttpPut("api/admin/invoice-issuers/stores/{storeId:int}")]
    [ProducesResponseType<InvoiceIssuerProfileDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpsertStore(int storeId, InvoiceIssuerProfileUpsertDto dto, CancellationToken ct) => Ok(await profiles.UpsertAsync(storeId, dto, ct));

    [Authorize(Roles = InvoiceSeriesRules.AccountantRole)]
    [HttpPost("api/admin/invoice-issuers/{profileId:int}/approve")]
    [ProducesResponseType<InvoiceIssuerProfileDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Approve(int profileId, InvoiceIssuerDecisionDto dto, CancellationToken ct) => Ok(await profiles.ApproveAsync(profileId, dto, ct));

    [Authorize(Roles = InvoiceSeriesRules.AccountantRole)]
    [HttpPost("api/admin/invoice-issuers/{profileId:int}/reject-revision")]
    [ProducesResponseType<InvoiceIssuerProfileDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RejectRevision(int profileId, InvoiceIssuerDecisionDto dto, CancellationToken ct) => Ok(await profiles.RejectRevisionAsync(profileId, dto, ct));

    [HttpGet("api/admin/invoice-issuers/{profileId:int}/revisions")]
    [ProducesResponseType<List<InvoiceIssuerRevisionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Revisions(int profileId, CancellationToken ct) => Ok(await profiles.GetRevisionsAsync(profileId, ct));
}
