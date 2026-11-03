import { formatMoney } from "@/lib/format";
import type { CheckoutSession } from "./types";

// Bảng tiền của phiên checkout: chỉ hiển thị số backend đã tính (một nguồn sự thật cho giá).
// Tổng = tạm tính + add-on + phí ship − giảm ship − giảm đơn − điểm thưởng = totalPromotionAppliedOrderPrice.
export function OrderSummary({ session, action }: { session: CheckoutSession; action?: React.ReactNode }) {
  const itemCount = session.checkoutItems.reduce((sum, item) => sum + item.quantity, 0);
  return (
    <div className="space-y-4 rounded-2xl bg-ink p-6 text-ink-foreground">
      <p className="display text-2xl">Đơn hàng</p>
      <dl className="space-y-2 text-sm">
        <Row label={`Tạm tính (${itemCount} sản phẩm)`} value={formatMoney(session.totalOrderSubtotal)} />
        {session.addOnAmount > 0 ? <Row label="Dịch vụ kèm theo" value={formatMoney(session.addOnAmount)} /> : null}
        <Row label="Phí vận chuyển" value={formatMoney(session.totalShippingFee)} />
        {session.discountShippingFee > 0 ? (
          <Row label="Giảm phí vận chuyển" value={`− ${formatMoney(session.discountShippingFee)}`} accent />
        ) : null}
        {session.discountOnTotal > 0 ? (
          <Row label="Khuyến mại" value={`− ${formatMoney(session.discountOnTotal)}`} accent />
        ) : null}
        {session.loyaltyDiscountAmount > 0 ? (
          <Row label="Điểm thưởng" value={`− ${formatMoney(session.loyaltyDiscountAmount)}`} accent />
        ) : null}
      </dl>
      <div className="flex items-baseline justify-between border-t border-ink-foreground/15 pt-4">
        <span className="text-sm">Tổng thanh toán</span>
        <span className="display text-3xl tabular-nums">{formatMoney(session.totalPromotionAppliedOrderPrice)}</span>
      </div>
      {action}
    </div>
  );
}

function Row({ label, value, accent }: { label: string; value: string; accent?: boolean }) {
  return (
    <div className="flex justify-between gap-4">
      <dt className="text-ink-foreground/70">{label}</dt>
      <dd className={accent ? "font-semibold text-accent" : "font-semibold tabular-nums"}>{value}</dd>
    </div>
  );
}
