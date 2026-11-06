"use client";

import { Ticket } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Badge, Skeleton } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { cn } from "@/lib/cn";
import { formatDate, formatMoney, formatNumber } from "@/lib/format";
import { useCheckoutLoyalty, useVoucherOptions } from "./checkout-api";

// Các lựa chọn phụ ở trang thanh toán: voucher trong ví, dùng điểm thưởng, bảo hiểm vận chuyển.
// Mọi số tiền vẫn do backend tính lại và trả về phiên mới.

// Ví voucher của khách (voucher được phát cho khách, không gõ mã; coupon gõ mã ở ô riêng). Backend tính sẵn cho phiên này:
// đang dùng / dùng được + tiết kiệm bao nhiêu / chưa dùng được + lý do, và gợi ý voucher lợi nhất. Bấm để dùng / bỏ.
const VOUCHERS_COLLAPSED = 3;

export function VoucherPicker({
  sessionId,
  busy,
  onApply,
  onRemove,
}: {
  sessionId: string;
  busy: boolean;
  onApply: (voucherId: number) => Promise<unknown>;
  onRemove: (voucherId: number) => void;
}) {
  const options = useVoucherOptions(sessionId);
  const [expanded, setExpanded] = useState(false);

  if (options.isPending) return <Skeleton className="h-16" />;
  const list = options.data ?? [];
  if (list.length === 0) return null;
  const shown = expanded ? list : list.slice(0, VOUCHERS_COLLAPSED);

  return (
    <div className="space-y-2">
      <p className="text-xs font-semibold uppercase tracking-wider">Voucher của bạn</p>
      <ul className="space-y-2">
        {shown.map((v) => (
          <li key={v.userVoucherId}>
            <div
              className={cn(
                "flex items-center gap-3 rounded-2xl border-2 p-3",
                v.isApplied
                  ? "border-ink bg-accent/15"
                  : v.isBest
                    ? "border-success/60 bg-success/5"
                    : "border-border",
                !v.canApply && "opacity-60",
              )}
            >
              <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-muted">
                <Ticket className="size-5" aria-hidden />
              </span>
              <div className="min-w-0 flex-1 space-y-0.5 text-sm">
                <p className="flex flex-wrap items-center gap-2 font-semibold">
                  {v.voucherName}
                  {v.isBest ? <Badge tone="success">Gợi ý tốt nhất</Badge> : null}
                  {v.isApplied ? <Badge tone="ink">Đang dùng</Badge> : null}
                </p>
                {v.canApply && !v.isApplied && v.estimatedSaving > 0 ? (
                  <p className="text-xs font-semibold text-success">Tiết kiệm {formatMoney(v.estimatedSaving)}</p>
                ) : null}
                {!v.canApply && v.reason ? <p className="text-xs text-muted-foreground">{v.reason}</p> : null}
                {v.description && v.canApply ? (
                  <p className="line-clamp-1 text-xs text-muted-foreground">{v.description}</p>
                ) : null}
                {v.expiresAt ? (
                  <p className="text-xs text-muted-foreground">HSD {formatDate(v.expiresAt)}</p>
                ) : null}
              </div>
              {v.isApplied ? (
                <Button variant="ghost" size="sm" disabled={busy} onClick={() => onRemove(v.voucherId)}>
                  Bỏ
                </Button>
              ) : (
                <Button
                  variant={v.isBest ? "primary" : "outline"}
                  size="sm"
                  disabled={busy || !v.canApply}
                  onClick={() => onApply(v.voucherId).catch(() => {})}
                >
                  Dùng
                </Button>
              )}
            </div>
          </li>
        ))}
      </ul>
      {list.length > VOUCHERS_COLLAPSED ? (
        <Button variant="link" size="sm" onClick={() => setExpanded((current) => !current)}>
          {expanded ? "Thu gọn" : `Xem thêm ${list.length - VOUCHERS_COLLAPSED} voucher`}
        </Button>
      ) : null}
    </div>
  );
}

// Số điểm hợp lệ để gửi: trong [min, max], số nguyên; 0 = bỏ dùng
export function clampPoints(value: number, min: number, max: number): number {
  if (!Number.isFinite(value) || value <= 0) return 0;
  const whole = Math.floor(value);
  if (whole < min) return min <= max ? min : 0;
  return Math.min(whole, max);
}

export function LoyaltyBox({
  sessionId,
  pointsUsed,
  busy,
  onApply,
}: {
  sessionId: string;
  pointsUsed: number;
  busy: boolean;
  onApply: (points: number) => void;
}) {
  const options = useCheckoutLoyalty(sessionId);
  const [value, setValue] = useState("");

  const o = options.data;
  if (!o || !o.enabled || (o.spendablePoints <= 0 && pointsUsed === 0)) return null;
  const canUse = o.maxUsablePoints >= o.minPoints && o.maxUsablePoints > 0;

  return (
    <div className="space-y-2 rounded-xl border border-border p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="text-sm font-semibold">Điểm thưởng</p>
        <Badge tone="accent">{formatNumber(o.spendablePoints)} điểm</Badge>
      </div>
      <p className="text-xs text-muted-foreground">
        1 điểm = {formatMoney(o.pointValue)} · tối đa {o.maxRedeemPercent}% đơn · tối thiểu {formatNumber(o.minPoints)} điểm · đơn này
        dùng được tối đa {formatNumber(o.maxUsablePoints)} điểm
      </p>
      {pointsUsed > 0 ? (
        <div className="flex flex-wrap items-center gap-2 text-sm">
          <span>
            Đang dùng {formatNumber(pointsUsed)} điểm (−{formatMoney(o.discountAmount)})
          </span>
          <Button variant="ghost" size="sm" disabled={busy} onClick={() => onApply(0)}>
            Bỏ dùng điểm
          </Button>
        </div>
      ) : canUse ? (
        <div className="flex gap-2">
          <Input
            type="number"
            inputMode="numeric"
            min={o.minPoints}
            max={o.maxUsablePoints}
            aria-label="Số điểm muốn dùng"
            placeholder={`${o.minPoints} – ${o.maxUsablePoints}`}
            value={value}
            onChange={(e) => setValue(e.target.value)}
          />
          <Button
            variant="outline"
            disabled={busy || clampPoints(Number(value), o.minPoints, o.maxUsablePoints) === 0}
            onClick={() => onApply(clampPoints(Number(value), o.minPoints, o.maxUsablePoints))}
          >
            Dùng
          </Button>
          <Button variant="ghost" disabled={busy} onClick={() => onApply(o.maxUsablePoints)}>
            Tối đa
          </Button>
        </div>
      ) : (
        <p className="text-xs text-muted-foreground">Chưa đủ điểm tối thiểu để dùng cho đơn này.</p>
      )}
    </div>
  );
}

export function InsuranceToggle({
  selected,
  insuredValue,
  busy,
  onChange,
}: {
  selected: boolean;
  insuredValue: number;
  busy: boolean;
  onChange: (enabled: boolean) => void;
}) {
  return (
    <label className="flex items-start gap-2 rounded-xl border border-border p-4 text-sm">
      <input type="checkbox" className="mt-1" checked={selected} disabled={busy} onChange={(e) => onChange(e.target.checked)} />
      <span>
        <span className="block font-semibold">Mua bảo hiểm vận chuyển</span>
        <span className="block text-xs text-muted-foreground">
          {selected && insuredValue > 0
            ? `Giá trị bảo hiểm ${formatMoney(insuredValue)}; phí đã cộng vào phí vận chuyển.`
            : "Bồi thường khi hàng mất / hư hỏng trong lúc vận chuyển; phí được báo lại ở phí vận chuyển."}
        </span>
      </span>
    </label>
  );
}
