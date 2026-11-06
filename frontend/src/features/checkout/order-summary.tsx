import { cn } from "@/lib/cn";
import { formatMoney } from "@/lib/format";
import { buildCheckoutBreakdown } from "./checkout-breakdown";
import type { CheckoutSession } from "./types";

// Bảng tiền của phiên checkout: chỉ hiển thị số backend đã tính (một nguồn sự thật cho giá), xếp theo nhóm:
// tiền hàng (từng dòng) → dịch vụ kèm theo → phí vận chuyển (từng sản phẩm / kho gửi) → các khoản giảm → tổng.
// Tổng = tạm tính + add-on + phí ship − giảm ship − khuyến mại − điểm thưởng = totalPromotionAppliedOrderPrice.
export function OrderSummary({ session, action }: { session: CheckoutSession; action?: React.ReactNode }) {
  const b = buildCheckoutBreakdown(session);

  return (
    <div className="space-y-5 rounded-2xl bg-ink p-6 text-ink-foreground">
      <p className="display text-2xl">Đơn hàng</p>

      <Group title={`Tiền hàng (${b.itemCount} sản phẩm)`}>
        {b.lines.map((line) => (
          <Row key={line.lineId} label={`${line.name} × ${line.quantity}`} value={formatMoney(line.amount)} small />
        ))}
        <Row label="Tạm tính" value={formatMoney(b.itemsSubtotal)} strong />
        {b.addOnAmount > 0 ? <Row label="Dịch vụ kèm theo" value={`+ ${formatMoney(b.addOnAmount)}`} /> : null}
      </Group>

      <Group title="Vận chuyển">
        {b.shippingLines.map((line) => (
          <Row key={line.label} label={line.label} hint={line.detail} value={formatMoney(line.fee)} small />
        ))}
        <Row
          label={session.shippingInsuranceSelected ? "Phí vận chuyển (gồm bảo hiểm)" : "Phí vận chuyển"}
          value={`+ ${formatMoney(b.shippingFee)}`}
          strong
        />
        {b.shippingDiscount > 0 ? (
          <Row label="Giảm phí vận chuyển" value={`− ${formatMoney(b.shippingDiscount)}`} accent />
        ) : null}
      </Group>

      {b.promotionDiscount > 0 || b.loyaltyDiscount > 0 ? (
        <Group title="Ưu đãi">
          {b.promotionDiscount > 0 ? (
            <Row
              label="Khuyến mại"
              hint={b.promotionNames.join(" · ") || undefined}
              value={`− ${formatMoney(b.promotionDiscount)}`}
              accent
            />
          ) : null}
          {b.loyaltyDiscount > 0 ? (
            <Row
              label={`Điểm thưởng (${b.loyaltyPoints.toLocaleString("vi-VN")} điểm)`}
              value={`− ${formatMoney(b.loyaltyDiscount)}`}
              accent
            />
          ) : null}
        </Group>
      ) : null}

      {b.codFee > 0 ? (
        <Group title="Thanh toán khi nhận hàng">
          <Row label="Phí thu hộ" value={formatMoney(b.codFee)} />
        </Group>
      ) : null}

      <div className="space-y-1 border-t border-ink-foreground/15 pt-4">
        <div className="flex items-baseline justify-between gap-4">
          <span className="text-sm">Tổng thanh toán</span>
          <span className="display text-3xl tabular-nums">{formatMoney(b.total)}</span>
        </div>
        {b.savings > 0 ? (
          <p className="text-right text-xs font-semibold text-accent">Bạn tiết kiệm {formatMoney(b.savings)}</p>
        ) : null}
      </div>
      {action}
    </div>
  );
}

function Group({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section className="space-y-2">
      <h3 className="text-[0.6875rem] font-semibold uppercase tracking-[0.14em] text-ink-foreground/50">{title}</h3>
      <dl className="space-y-2 text-sm">{children}</dl>
    </section>
  );
}

function Row({
  label,
  hint,
  value,
  accent,
  strong,
  small,
}: {
  label: string;
  hint?: string;
  value: string;
  accent?: boolean;
  strong?: boolean;
  small?: boolean;
}) {
  return (
    <div className={cn("flex justify-between gap-4", small && "text-xs")}>
      <dt className="min-w-0 text-ink-foreground/70">
        <span className={cn("block", small && "line-clamp-1")}>{label}</span>
        {hint ? <span className="block text-[0.6875rem] text-ink-foreground/45">{hint}</span> : null}
      </dt>
      <dd
        className={cn(
          "shrink-0 tabular-nums",
          accent ? "font-semibold text-accent" : strong ? "font-semibold" : "text-ink-foreground/85",
        )}
      >
        {value}
      </dd>
    </div>
  );
}
