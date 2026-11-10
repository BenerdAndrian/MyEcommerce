using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// P6b (user 2026-10-22): người mua trên hóa đơn — khách CÁ NHÂN hoặc CÔNG TY.
// - Theo từng đơn (OrderInvoiceInfo): khách khai trước khi hóa đơn được lập.
// - Mặc định của khách (CustomerInvoiceProfile): dùng cho mọi đơn chưa khai riêng (khách mua cho công ty thường xuyên).
// - Không khai gì: cá nhân, tên người nhận hàng (như trước P6b).
public enum InvoiceBuyerType
{
    Individual = 0,
    Company = 1
}

public abstract class InvoiceBuyerFields : Entity
{
    public InvoiceBuyerType BuyerType { get; set; }

    // Cá nhân: họ tên (trống = tên người nhận hàng); công ty: tên đơn vị (bắt buộc)
    [StringLength(200)]
    public string? Name { get; set; }

    // Công ty: MST bắt buộc; cá nhân: MST cá nhân / số định danh tùy chọn
    [StringLength(20)]
    public string? TaxCode { get; set; }

    [StringLength(500)]
    public string? Address { get; set; }

    // Nơi nhận hóa đơn (trống = email tài khoản)
    [StringLength(200)]
    public string? Email { get; set; }

    public DateTime UpdatedAt { get; set; }
}

public class OrderInvoiceInfo : InvoiceBuyerFields
{
    public int OrderId { get; set; }
}

public class CustomerInvoiceProfile : InvoiceBuyerFields
{
    public int UserId { get; set; }
}

public class OrderInvoiceInfoConfiguration : IEntityTypeConfiguration<OrderInvoiceInfo>
{
    public void Configure(EntityTypeBuilder<OrderInvoiceInfo> builder)
    {
        builder.ToTable("OrderInvoiceInfos");
        builder.HasIndex(x => x.OrderId).IsUnique();
        builder.HasOne<es.Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class CustomerInvoiceProfileConfiguration : IEntityTypeConfiguration<CustomerInvoiceProfile>
{
    public void Configure(EntityTypeBuilder<CustomerInvoiceProfile> builder)
    {
        builder.ToTable("CustomerInvoiceProfiles");
        builder.HasIndex(x => x.UserId).IsUnique();
        builder.HasOne<es.User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class InvoiceBuyerDto
{
    public InvoiceBuyerType BuyerType { get; set; }
    [StringLength(200)] public string? Name { get; set; }
    [StringLength(20)] public string? TaxCode { get; set; }
    [StringLength(500)] public string? Address { get; set; }
    [StringLength(200)] public string? Email { get; set; }
}

// Người mua đã chốt cho hóa đơn
public sealed record InvoiceBuyer(InvoiceBuyerType Type, string Name, string? TaxCode, string? Address, string? Email);

// Luật thuần: kiểm + chuẩn hóa thông tin người mua, và chọn nguồn (đơn > mặc định của khách > người nhận hàng)
public static partial class InvoiceBuyerRules
{
    // MST đơn vị: 10 số, hoặc 10 số + "-" + 3 số (chi nhánh / đơn vị phụ thuộc)
    [GeneratedRegex(@"^\d{10}(-\d{3})?$")]
    private static partial Regex CompanyTaxCode();

    // Cá nhân: MST cá nhân 10 số hoặc số định danh cá nhân 12 số
    [GeneratedRegex(@"^(\d{10}|\d{12})$")]
    private static partial Regex PersonalTaxCode();

    // Một luật MST cho người mua và người bán (hồ sơ phát hành, I2)
    public static bool IsCompanyTaxCode(string taxCode) => CompanyTaxCode().IsMatch(taxCode);
    public static bool IsPersonalTaxCode(string taxCode) => PersonalTaxCode().IsMatch(taxCode);

    public static InvoiceBuyerDto Normalize(InvoiceBuyerDto dto)
    {
        if (!Enum.IsDefined(dto.BuyerType))
            throw new BadRequestException("Loại người mua không hợp lệ.");
        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        var result = new InvoiceBuyerDto
        {
            BuyerType = dto.BuyerType,
            Name = Clean(dto.Name),
            TaxCode = Clean(dto.TaxCode)?.Replace(" ", ""),
            Address = Clean(dto.Address),
            Email = Clean(dto.Email)
        };

        if (result.BuyerType == InvoiceBuyerType.Company)
        {
            if (result.Name == null)
                throw new BadRequestException("Xuất hóa đơn công ty cần tên đơn vị.");
            if (result.TaxCode == null || !CompanyTaxCode().IsMatch(result.TaxCode))
                throw new BadRequestException("Mã số thuế đơn vị gồm 10 số (hoặc 10 số-3 số với chi nhánh).");
            if (result.Address == null)
                throw new BadRequestException("Xuất hóa đơn công ty cần địa chỉ đơn vị.");
        }
        else if (result.TaxCode != null && !PersonalTaxCode().IsMatch(result.TaxCode))
            throw new BadRequestException("Mã số thuế cá nhân gồm 10 số hoặc số định danh 12 số.");

        if (result.Email != null && (!System.Net.Mail.MailAddress.TryCreate(result.Email, out var mail) || mail.Address != result.Email))
            throw new BadRequestException($"Email '{result.Email}' không hợp lệ.");
        return result;
    }

    public static InvoiceBuyer Resolve(InvoiceBuyerFields? orderInfo, InvoiceBuyerFields? profile, string receiverName, string? accountEmail, string? shippingAddress)
    {
        var source = orderInfo ?? profile;
        if (source == null)
            return new InvoiceBuyer(InvoiceBuyerType.Individual, receiverName, null, shippingAddress, accountEmail);

        return source.BuyerType == InvoiceBuyerType.Company
            ? new InvoiceBuyer(InvoiceBuyerType.Company, source.Name!, source.TaxCode, source.Address, source.Email ?? accountEmail)
            : new InvoiceBuyer(InvoiceBuyerType.Individual, source.Name ?? receiverName, source.TaxCode, source.Address ?? shippingAddress, source.Email ?? accountEmail);
    }

    public static void Apply(InvoiceBuyerFields target, InvoiceBuyerDto normalized, DateTime now)
    {
        target.BuyerType = normalized.BuyerType;
        target.Name = normalized.Name;
        target.TaxCode = normalized.TaxCode;
        target.Address = normalized.Address;
        target.Email = normalized.Email;
        target.UpdatedAt = now;
    }

    public static InvoiceBuyerDto ToDto(InvoiceBuyerFields x) =>
        new() { BuyerType = x.BuyerType, Name = x.Name, TaxCode = x.TaxCode, Address = x.Address, Email = x.Email };
}

// Khách khai người mua cho 1 đơn (trước khi hóa đơn được lập) hoặc lưu mặc định
public interface IInvoiceBuyerService
{
    Task<InvoiceBuyerDto?> GetForMyOrderAsync(int orderId, CancellationToken cancellationToken = default);
    Task<InvoiceBuyerDto> SetForMyOrderAsync(int orderId, InvoiceBuyerDto dto, CancellationToken cancellationToken = default);
    Task<InvoiceBuyerDto?> GetMyProfileAsync(CancellationToken cancellationToken = default);
    Task<InvoiceBuyerDto> SetMyProfileAsync(InvoiceBuyerDto dto, CancellationToken cancellationToken = default);
    Task DeleteMyProfileAsync(CancellationToken cancellationToken = default);
}

public class InvoiceBuyerService(StoreDbContext db, ICurrentUserService currentUser, TimeProvider timeProvider) : IInvoiceBuyerService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task<InvoiceBuyerDto?> GetForMyOrderAsync(int orderId, CancellationToken cancellationToken = default)
    {
        await EnsureMyOrderAsync(orderId, cancellationToken);
        var info = await db.Set<OrderInvoiceInfo>().AsNoTracking().FirstOrDefaultAsync(x => x.OrderId == orderId, cancellationToken);
        return info == null ? null : InvoiceBuyerRules.ToDto(info);
    }

    public async Task<InvoiceBuyerDto> SetForMyOrderAsync(int orderId, InvoiceBuyerDto dto, CancellationToken cancellationToken = default)
    {
        var status = await EnsureMyOrderAsync(orderId, cancellationToken);
        if (status is OrderFulfillmentStatus.Cancelled)
            throw new BadRequestException("Đơn đã hủy.");
        // Hóa đơn đã lập (đã chốt người mua) → khách liên hệ shop, kế toán sửa trước khi phát hành
        if (await db.Set<SalesInvoice>().AnyAsync(x => x.OrderId == orderId, cancellationToken))
            throw new BadRequestException("Hóa đơn của đơn này đã được lập; liên hệ cửa hàng để điều chỉnh thông tin xuất hóa đơn.");

        var normalized = InvoiceBuyerRules.Normalize(dto);
        var info = await db.Set<OrderInvoiceInfo>().FirstOrDefaultAsync(x => x.OrderId == orderId, cancellationToken);
        if (info == null)
            db.Set<OrderInvoiceInfo>().Add(info = new OrderInvoiceInfo { OrderId = orderId });
        InvoiceBuyerRules.Apply(info, normalized, Now);
        await db.SaveChangesAsync(cancellationToken);   // 2 request cùng lúc → unique OrderId → 409
        return InvoiceBuyerRules.ToDto(info);
    }

    public async Task<InvoiceBuyerDto?> GetMyProfileAsync(CancellationToken cancellationToken = default)
    {
        var profile = await db.Set<CustomerInvoiceProfile>().AsNoTracking().FirstOrDefaultAsync(x => x.UserId == currentUser.UserId, cancellationToken);
        return profile == null ? null : InvoiceBuyerRules.ToDto(profile);
    }

    public async Task<InvoiceBuyerDto> SetMyProfileAsync(InvoiceBuyerDto dto, CancellationToken cancellationToken = default)
    {
        var normalized = InvoiceBuyerRules.Normalize(dto);
        var profile = await db.Set<CustomerInvoiceProfile>().FirstOrDefaultAsync(x => x.UserId == currentUser.UserId, cancellationToken);
        if (profile == null)
            db.Set<CustomerInvoiceProfile>().Add(profile = new CustomerInvoiceProfile { UserId = currentUser.UserId });
        InvoiceBuyerRules.Apply(profile, normalized, Now);
        await db.SaveChangesAsync(cancellationToken);
        return InvoiceBuyerRules.ToDto(profile);
    }

    public async Task DeleteMyProfileAsync(CancellationToken cancellationToken = default) =>
        await db.Set<CustomerInvoiceProfile>().Where(x => x.UserId == currentUser.UserId).ExecuteDeleteAsync(cancellationToken);

    // Phạm vi chủ đơn trong truy vấn: đơn người khác = 404
    private async Task<OrderFulfillmentStatus> EnsureMyOrderAsync(int orderId, CancellationToken cancellationToken) =>
        await db.Set<es.Order>().Where(x => x.Id == orderId && x.UserID == currentUser.UserId)
            .Select(x => (OrderFulfillmentStatus?)x.OrderFulfillmentStatus).FirstOrDefaultAsync(cancellationToken)
        ?? throw new NotFoundException("Không tìm thấy đơn hàng.");
}

[ApiController]
[Authorize]
public class InvoiceBuyerController(IInvoiceBuyerService buyers) : ControllerBase
{
    [HttpGet("api/Order/me/{orderId:int}/invoice-info")]
    [ProducesResponseType<InvoiceBuyerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> GetForOrder(int orderId, CancellationToken ct) =>
        await buyers.GetForMyOrderAsync(orderId, ct) is { } info ? Ok(info) : NoContent();

    [HttpPut("api/Order/me/{orderId:int}/invoice-info")]
    [ProducesResponseType<InvoiceBuyerDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetForOrder(int orderId, InvoiceBuyerDto dto, CancellationToken ct) => Ok(await buyers.SetForMyOrderAsync(orderId, dto, ct));

    [HttpGet("api/users/me/invoice-profile")]
    [ProducesResponseType<InvoiceBuyerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> GetProfile(CancellationToken ct) =>
        await buyers.GetMyProfileAsync(ct) is { } profile ? Ok(profile) : NoContent();

    [HttpPut("api/users/me/invoice-profile")]
    [ProducesResponseType<InvoiceBuyerDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetProfile(InvoiceBuyerDto dto, CancellationToken ct) => Ok(await buyers.SetMyProfileAsync(dto, ct));

    [HttpDelete("api/users/me/invoice-profile")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteProfile(CancellationToken ct)
    {
        await buyers.DeleteMyProfileAsync(ct);
        return NoContent();
    }
}
