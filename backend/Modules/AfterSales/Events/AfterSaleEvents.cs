using Microsoft.EntityFrameworkCore.ChangeTracking;

// Sự kiện của yêu cầu đổi/trả. Chỉ mang Id: handler đọc người nhận (khách, kho) từ DB lúc gửi.
public sealed record AfterSaleRequested(int AfterSaleId, int OrderId, int UserId, AfterSaleType Type) : DomainEvent;

public sealed record AfterSaleStatusChanged(int AfterSaleId, AfterSaleRequestStatus From, AfterSaleRequestStatus To) : DomainEvent;

public sealed record AfterSaleInspected(int AfterSaleId, bool Passed) : DomainEvent;

public sealed record AfterSaleReturnReceived(int AfterSaleId) : DomainEvent;

public sealed record AfterSaleHandoverOverdue(int AfterSaleId) : DomainEvent;

public sealed record AfterSaleHandoverExtended(int AfterSaleId, DateTime Deadline) : DomainEvent;

// Khách phải trả thêm qua VNPay: chênh lệch đổi hàng (policy 22) hoặc phí gửi trả (policy 23)
public sealed record AfterSalePaymentRequired(int AfterSaleId, PaymentPurpose Purpose, decimal Amount) : DomainEvent;

// Kho có thể tạo vận đơn hàng đổi / gửi trả (chênh lệch ≤ 0 khi kiểm định, hoặc khách đã thanh toán)
public sealed record AfterSaleReadyToShip(int AfterSaleId, AfterSaleShipmentPurpose Purpose, bool AfterPayment) : DomainEvent;

public sealed class AfterSaleChangeEventSource : IEntityChangeEventSource
{
    public IEnumerable<DomainEvent> Collect(IEnumerable<EntityEntry> modifiedEntries)
    {
        foreach (var entry in modifiedEntries)
        {
            if (entry.Entity is AfterSales afterSale)
            {
                foreach (var e in FromAfterSale(entry, afterSale))
                    yield return e;
            }
            else if (entry.Entity is es.Payment { AfterSaleId: { } afterSaleId } payment &&
                     EntityChanges.Changed<PaymentStatus>(entry, nameof(es.Payment.PaymentStatus), out _) &&
                     payment.PaymentStatus == PaymentStatus.Paid)
            {
                yield return new AfterSaleReadyToShip(afterSaleId, payment.Purpose switch
                {
                    PaymentPurpose.AfterSaleShipping => AfterSaleShipmentPurpose.SendBack,
                    // 2026-11-01: khách đã trả phần chênh phí gửi trả → kho mua nhãn trả hàng
                    PaymentPurpose.AfterSaleReturnShippingDifference => AfterSaleShipmentPurpose.Return,
                    _ => AfterSaleShipmentPurpose.Replacement
                }, AfterPayment: true);
            }
        }
    }

    private static IEnumerable<DomainEvent> FromAfterSale(EntityEntry entry, AfterSales afterSale)
    {
        if (EntityChanges.Changed<AfterSaleRequestStatus>(entry, nameof(AfterSales.AfterSaleRequestStatus), out var from))
            yield return new AfterSaleStatusChanged(afterSale.Id, from, afterSale.AfterSaleRequestStatus);

        if (EntityChanges.Changed<InspectionStatus>(entry, nameof(AfterSales.InspectionStatus), out var inspectedFrom) &&
            inspectedFrom == InspectionStatus.Pending)
        {
            yield return new AfterSaleInspected(afterSale.Id, afterSale.InspectionStatus == InspectionStatus.Approved);
        }

        if (EntityChanges.BecameSet(entry, nameof(AfterSales.ReturnReceivedAt)))
            yield return new AfterSaleReturnReceived(afterSale.Id);

        if (EntityChanges.BecameSet(entry, nameof(AfterSales.HandoverOverdueAt)))
            yield return new AfterSaleHandoverOverdue(afterSale.Id);

        // Lần đặt đầu tiên là lúc duyệt (không phải gia hạn)
        if (EntityChanges.Changed<DateTime?>(entry, nameof(AfterSales.ReturnHandoverDeadline), out var oldDeadline) &&
            oldDeadline != null && afterSale.ReturnHandoverDeadline is { } deadline)
        {
            yield return new AfterSaleHandoverExtended(afterSale.Id, deadline);
        }

        // Khách chịu phí gửi hàng đổi và khoản thu gộp đã báo: thông báo đi theo khoản gộp (ExchangeChargeAmount) bên dưới
        if (EntityChanges.BecameSet(entry, nameof(AfterSales.PriceGapAmount)) &&
            !(afterSale.CustomerPaysReplacementShipping && afterSale.ExchangeChargeAmount != null))
        {
            yield return afterSale.PriceGapAmount > 0m
                ? new AfterSalePaymentRequired(afterSale.Id, PaymentPurpose.AfterSalePriceGap, afterSale.PriceGapAmount.Value)
                : new AfterSaleReadyToShip(afterSale.Id, AfterSaleShipmentPurpose.Replacement, AfterPayment: false);
        }

        if (EntityChanges.BecameSet(entry, nameof(AfterSales.ReturnShippingDifferenceAmount)) && afterSale.ReturnShippingDifferenceAmount > 0m)
        {
            yield return new AfterSalePaymentRequired(
                afterSale.Id, PaymentPurpose.AfterSaleReturnShippingDifference, afterSale.ReturnShippingDifferenceAmount!.Value);
        }

        if (EntityChanges.BecameSet(entry, nameof(AfterSales.ExchangeChargeAmount)) && afterSale.ExchangeChargeAmount > 0m)
        {
            yield return new AfterSalePaymentRequired(
                afterSale.Id, PaymentPurpose.AfterSaleExchangeCharge, afterSale.ExchangeChargeAmount!.Value);
        }

        // Phần bù: mỗi lần yêu cầu bù đặt lại số (vận đơn khác có thể cần bù) → Changed, không chỉ lần đầu
        if (EntityChanges.Changed<decimal?>(entry, nameof(AfterSales.ReplacementShippingAmount), out _) && afterSale.ReplacementShippingAmount > 0m)
        {
            yield return new AfterSalePaymentRequired(
                afterSale.Id, PaymentPurpose.AfterSaleReplacementShipping, afterSale.ReplacementShippingAmount!.Value);
        }

        if (EntityChanges.BecameSet(entry, nameof(AfterSales.SendBackShippingAmount)) && afterSale.SendBackShippingAmount > 0m)
        {
            yield return new AfterSalePaymentRequired(
                afterSale.Id, PaymentPurpose.AfterSaleShipping, afterSale.SendBackShippingAmount!.Value);
        }
    }
}
