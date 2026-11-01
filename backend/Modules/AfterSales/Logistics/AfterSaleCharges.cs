using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Khoản thu gộp của đổi hàng (user 2026-11-01): khách trả MỘT lần (Payment purpose AfterSaleExchangeCharge) cho chênh lệch giá +
// phí gửi hàng đổi của mọi kho; mỗi khoản vẫn là một dòng riêng để đối soát (dòng nào, kho nào, bao nhiêu, thuộc payment nào).
// Phần bù khi giá nhãn thật cao hơn giá đã thu là một dòng TopUp với payment riêng (AfterSaleReplacementShipping).
public enum AfterSaleChargeKind
{
    PriceGap = 1,
    ReplacementShipping = 2,
    ReplacementShippingTopUp = 3
}

public class AfterSaleChargeLine : Entity
{
    public int AfterSaleId { get; set; }
    public int PaymentId { get; set; }
    public es.Payment? Payment { get; set; }
    public AfterSaleChargeKind Kind { get; set; }
    // Phí gửi hàng đổi: kho gửi + số lượng theo kế hoạch lúc báo phí; phần bù: vận đơn cần bù
    public int? WarehouseId { get; set; }
    public int? Quantity { get; set; }
    public int? ShipmentId { get; set; }
    public decimal Amount { get; set; }
    // Unique: một dòng mỗi (after-sale, loại, kho / vận đơn) → báo phí / bù lặp lại không ghi thêm
    public string IdempotencyKey { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class AfterSaleChargeLineConfiguration : IEntityTypeConfiguration<AfterSaleChargeLine>
{
    public void Configure(EntityTypeBuilder<AfterSaleChargeLine> builder)
    {
        builder.ToTable("AfterSaleChargeLines");
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(120);
        builder.HasIndex(x => x.IdempotencyKey).IsUnique();
        builder.HasIndex(x => x.AfterSaleId);
        builder.HasOne<AfterSales>().WithMany().HasForeignKey(x => x.AfterSaleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Payment).WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public static class AfterSaleChargeRules
{
    public static string LineKey(int afterSaleId, AfterSaleChargeKind kind, int? warehouseId) =>
        $"aftersale:{afterSaleId}:charge:{(int)kind}:{warehouseId?.ToString() ?? "-"}";

    public static string TopUpKey(int afterSaleId, int shipmentId) => $"aftersale:{afterSaleId}:charge:topup:{shipmentId}";

    // Số đã thu (payment Paid) cho phí gửi hàng đổi của một kho, gồm phần bù của các vận đơn thuộc kho đó
    public static decimal CoveredShipping(IEnumerable<(AfterSaleChargeLine Line, bool Paid)> lines, int warehouseId, IReadOnlySet<int> shipmentIdsOfWarehouse) =>
        lines.Where(x => x.Paid && (
                (x.Line.Kind == AfterSaleChargeKind.ReplacementShipping && x.Line.WarehouseId == warehouseId) ||
                (x.Line.Kind == AfterSaleChargeKind.ReplacementShippingTopUp && x.Line.ShipmentId is { } s && shipmentIdsOfWarehouse.Contains(s))))
            .Sum(x => x.Line.Amount);

    // Phần khách phải bù trước khi mua nhãn (không âm)
    public static decimal TopUp(decimal labelCost, decimal covered) => Math.Max(0m, labelCost - covered);

    // Lúc hoàn tất: phí ship đã thu (đã trả) − phí nhãn thật đã mua → phần hoàn lại khách (không âm)
    public static decimal Overpaid(decimal chargedShipping, decimal actualShipping) => Math.Max(0m, chargedShipping - actualShipping);
}

// Đổi hàng hoàn tất (hàng đổi đã giao hết) → quyết toán phí gửi hàng đổi thu dư (outbox, at-least-once; idempotent theo payment)
public sealed class ExchangeChargeSettlementHandler(IAfterSaleLogisticsService logistics) : IDomainEventHandler<AfterSaleStatusChanged>
{
    public Task HandleAsync(AfterSaleStatusChanged domainEvent, CancellationToken cancellationToken) =>
        domainEvent.To == AfterSaleRequestStatus.Completed
            ? logistics.SettleExchangeChargeOnCompletionAsync(domainEvent.AfterSaleId, cancellationToken)
            : Task.CompletedTask;
}
