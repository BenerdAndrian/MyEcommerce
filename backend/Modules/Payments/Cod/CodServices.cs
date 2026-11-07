using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// COD (design/cod.md §2, user duyệt 2026-11-06): điều kiện được chọn COD của một đơn, ghi khách "bom hàng", số tiền thu theo kiện.

// Một đơn COD bị hoàn vì khách không nhận (Admin chọn lỗi "khách" khi chốt đơn giao thất bại) — mỗi đơn một dòng
public class CodRefusal : Entity
{
    public int UserId { get; set; }
    public int OrderId { get; set; }
    public DateTime RecordedAt { get; set; }
    public int RecordedByUserId { get; set; }
}

// Admin mở lại COD cho khách: các lần bom hàng trước thời điểm này không còn tính (money trail: không xóa dòng nào)
public class CodRefusalReset : Entity
{
    public int UserId { get; set; }
    public DateTime At { get; set; }
    public int ByUserId { get; set; }
    public string Reason { get; set; } = "";
}

public class CodRefusalConfiguration : IEntityTypeConfiguration<CodRefusal>, IEntityTypeConfiguration<CodRefusalReset>
{
    public void Configure(EntityTypeBuilder<CodRefusal> builder)
    {
        builder.ToTable("CodRefusals");
        // ⚙️ Một đơn chỉ tính một lần (chốt giao thất bại vốn một lần / đơn)
        builder.HasIndex(x => x.OrderId).IsUnique();
        builder.HasIndex(x => new { x.UserId, x.RecordedAt });
    }

    public void Configure(EntityTypeBuilder<CodRefusalReset> builder)
    {
        builder.ToTable("CodRefusalResets");
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasIndex(x => new { x.UserId, x.At });
    }
}

public interface ICodEligibility
{
    // Đơn này (khách, địa chỉ, hãng của mọi kiện, tổng tiền) được chọn COD không, kèm lý do
    Task<CodDecision> CheckAsync(int userId, string? countryCode, IReadOnlyCollection<string> providers, decimal total, CancellationToken ct = default);
    // Mức phí thu hộ khách trả hiện tại của shop (0 + 0 = shop chịu); phí = CodFeeRules.Fee(tổng trước phí, mức, tiền tệ)
    Task<CodFeeTerms> FeeTermsAsync(CancellationToken ct = default);
}

public interface ICodRefusals
{
    // Số đơn bom hàng tính vào giới hạn: trong cửa sổ ngày gần nhất, sau lần Admin mở lại gần nhất
    Task<int> CountAsync(int userId, CancellationToken ct = default);
    // Ghi một đơn COD bị hoàn vì khách không nhận (chưa SaveChanges — trong transaction của người gọi). Đơn không phải COD → bỏ qua.
    Task RecordIfCodAsync(int orderId, int userId, int recordedByUserId, CancellationToken ct = default);
}

public interface ICodAmounts
{
    // Số tiền hãng thu ở từng kiện (ParcelId → tiền) của mọi kiện giao hàng của đơn chứa shipment này;
    // null = đơn không phải COD còn chờ thu / shipment after-sale (không thu hộ)
    Task<IReadOnlyDictionary<int, decimal>?> ForOrderOfShipmentAsync(int shipmentId, CancellationToken ct = default);
}

public sealed class CodEligibility(ICodAvailabilityPolicy policy, ICodRefusals refusals, IBusinessSettingsService settings) : ICodEligibility
{
    public async Task<CodDecision> CheckAsync(int userId, string? countryCode, IReadOnlyCollection<string> providers, decimal total, CancellationToken ct = default)
    {
        var market = policy.IsAvailable(countryCode);
        if (!market)
            return CodDecision.No(CodEligibilityRules.MarketMessage);
        var limit = await settings.GetIntAsync(BusinessSettingKeys.CodRefusalLimit, ct);
        var reason = CodEligibilityRules.Blocker(
            market, providers, policy.SupportsProvider, total,
            await settings.GetIntAsync(BusinessSettingKeys.CodMaxOrderAmount, ct),
            limit > 0 ? await refusals.CountAsync(userId, ct) : 0,
            limit);
        return reason == null ? CodDecision.Yes : CodDecision.No(reason);
    }

    public async Task<CodFeeTerms> FeeTermsAsync(CancellationToken ct = default) =>
        new(await settings.GetIntAsync(BusinessSettingKeys.CodFeeFixed, ct),
            await settings.GetIntAsync(BusinessSettingKeys.CodFeePerMille, ct));
}

public sealed class CodRefusals(StoreDbContext db, IBusinessSettingsService settings) : ICodRefusals
{
    public async Task<int> CountAsync(int userId, CancellationToken ct = default)
    {
        var windowDays = await settings.GetIntAsync(BusinessSettingKeys.CodRefusalWindowDays, ct);
        var since = DateTime.UtcNow.AddDays(-windowDays);
        var lastReset = await db.Set<CodRefusalReset>().AsNoTracking()
            .Where(x => x.UserId == userId).MaxAsync(x => (DateTime?)x.At, ct);
        if (lastReset > since)
            since = lastReset.Value;
        return await db.Set<CodRefusal>().AsNoTracking().CountAsync(x => x.UserId == userId && x.RecordedAt > since, ct);
    }

    public async Task RecordIfCodAsync(int orderId, int userId, int recordedByUserId, CancellationToken ct = default)
    {
        var isCod = await db.Set<Payment>().AsNoTracking()
            .AnyAsync(x => x.OrderId == orderId && x.Purpose == PaymentPurpose.Order && x.PaymentMethods.PaymentMethodType == PaymentMethodType.Cod, ct);
        if (!isCod || await db.Set<CodRefusal>().AnyAsync(x => x.OrderId == orderId, ct))
            return;
        db.Add(new CodRefusal { OrderId = orderId, UserId = userId, RecordedAt = DateTime.UtcNow, RecordedByUserId = recordedByUserId });
    }
}

// Tiền hãng đã thu của khách cho một đơn COD: kiện giao hàng có thu hộ đã giao (hoặc đã chuyển tiền về). 0 = không phải COD /
// chưa giao kiện nào. Dùng làm gốc hoàn tiền khi hãng chưa chuyển tiền về (RefundablePaymentRules, design/cod.md §6).
public interface ICodCollections
{
    Task<decimal> CollectedByCarrierAsync(int orderId, CancellationToken ct = default);
}

public sealed class CodCollections(StoreDbContext db) : ICodCollections
{
    public async Task<decimal> CollectedByCarrierAsync(int orderId, CancellationToken ct = default) =>
        await db.Set<Parcel>().AsNoTracking()
            .Where(p => p.OrderWarehouseShipment.OrderWarehouse.OrderId == orderId
                        && p.OrderWarehouseShipment.AftersaleId == null
                        && p.CodAmount > 0m
                        && (p.Status == ParcelStatus.Delivered || p.CodTransferredAt != null))
            .SumAsync(p => p.CodAmount ?? 0m, ct);
}

public sealed class CodAmounts(StoreDbContext db) : ICodAmounts
{
    public async Task<IReadOnlyDictionary<int, decimal>?> ForOrderOfShipmentAsync(int shipmentId, CancellationToken ct = default)
    {
        var shipment = await db.Set<OrderWarehouseShipment>().AsNoTracking()
            .Where(x => x.Id == shipmentId)
            .Select(x => new { x.Id, x.AftersaleId, OrderId = x.OrderWarehouse.OrderId, x.OrderWarehouse.Order.Currency })
            .SingleAsync(ct);
        if (shipment.AftersaleId != null)
            return null;
        var cod = await db.Set<Payment>().AsNoTracking()
            .AnyAsync(x => x.OrderId == shipment.OrderId && x.Purpose == PaymentPurpose.Order
                           && x.PaymentStatus == PaymentStatus.Pending && x.PaymentMethods.PaymentMethodType == PaymentMethodType.Cod, ct);
        if (!cod)
            return null;

        var items = await db.Set<OrderItem>().AsNoTracking().Include(x => x.AddOns)
            .Where(x => x.OrderID == shipment.OrderId)
            .ToListAsync(ct);
        var lines = await db.Set<Parcel>().AsNoTracking()
            .Where(p => p.OrderWarehouseShipment.OrderWarehouse.OrderId == shipment.OrderId
                        && p.OrderWarehouseShipment.AftersaleId == null
                        && p.OrderWarehouseShipment.ShippingType == ShippingType.DeliveryShipment)
            .SelectMany(p => p.ParcelItems, (p, i) => new { ParcelId = p.Id, i.OrderItemId, i.Quantity })
            .ToListAsync(ct);
        return CodAmountRules.PerParcel(
            items.Select(x => (x.Id, x.Quantity, OrderItemPricing.PaidProductAmount(x) + OrderItemPricing.PaidAddOnsAmount(x) + OrderItemPricing.PaidShippingAmount(x) + x.CodFeeAmount)).ToList(),
            lines.Select(x => (x.ParcelId, x.OrderItemId, x.Quantity)).ToList(),
            shipment.Currency);
    }
}

public class CodCustomerStatusDto
{
    public int UserId { get; set; }
    public int Refusals { get; set; }
    public int RefusalLimit { get; set; }
    public bool Blocked { get; set; }
}

public class CodResetRequest
{
    public string Reason { get; set; } = "";
}

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/cod/customers/{userId:int}")]
public class CodAdminController(StoreDbContext db, ICodRefusals refusals, IBusinessSettingsService settings, ICurrentUserService currentUser) : ControllerBase
{
    // GET api/admin/cod/customers/{userId} — số lần bom hàng đang tính + đã bị tắt COD chưa
    [HttpGet]
    public async Task<ActionResult<CodCustomerStatusDto>> Get(int userId, CancellationToken ct)
    {
        var count = await refusals.CountAsync(userId, ct);
        var limit = await settings.GetIntAsync(BusinessSettingKeys.CodRefusalLimit, ct);
        return Ok(new CodCustomerStatusDto { UserId = userId, Refusals = count, RefusalLimit = limit, Blocked = limit > 0 && count >= limit });
    }

    // POST api/admin/cod/customers/{userId}/reset — mở lại COD cho khách (lý do bắt buộc); lần bom hàng cũ không còn tính
    [HttpPost("reset")]
    public async Task<ActionResult<CodCustomerStatusDto>> Reset(int userId, CodResetRequest request, CancellationToken ct)
    {
        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length < 5 || reason.Length > 500)
            throw new BadRequestException("Nhập lý do mở lại COD (5–500 ký tự).");
        db.Add(new CodRefusalReset { UserId = userId, At = DateTime.UtcNow, ByUserId = currentUser.UserId, Reason = reason });
        await db.SaveChangesAsync(ct);
        return await Get(userId, ct);
    }
}
