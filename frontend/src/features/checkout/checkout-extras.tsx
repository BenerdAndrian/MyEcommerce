"use client";

import { Ticket } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Badge, Skeleton } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { useMyVouchers } from "@/features/vouchers/voucher-wallet";
import { formatMoney, formatNumber } from "@/lib/format";
import { useCheckoutLoyalty } from "./checkout-api";

// Các lựa chọn phụ ở trang thanh toán: voucher trong ví, dùng điểm thưởng, bảo hiểm vận chuyển.
// Mọi số tiền vẫn do backend tính lại và trả về phiên mới.

// Voucher dùng được trong ví: bấm để áp dụng / bỏ (backend kiểm điều kiện của chương trình)
export function VoucherPicker({
  busy,
  onApply,
  onRemove,
}: {
  busy: boolean;
  onApply: (voucherId: number) => Promise<unknown>;
  onRemove: (voucherId: number) => void;
}) {
  const vouchers = useMyVouchers();
  // Phiên không trả id voucher đã áp → nhớ trong trang để gỡ ra được
  const [applied, setApplied] = useState<number[]>([]);
  const usable = vouchers.data?.filter((v) => v.isUsable) ?? [];

  if (vouchers.isPending) return <Skeleton className="h-12" />;
  if (usable.length === 0) return null;

  return (
    <div className="space-y-2">
      <p className="text-xs font-semibold uppercase tracking-wider">Voucher của bạn</p>
      <ul className="flex flex-wrap gap-2">
        {usable.map((v) => {
          const isApplied = applied.includes(v.voucherId);
          return (
            <li key={v.userVoucherId}>
              <button
                type="button"
                disabled={busy}
                aria-pressed={isApplied}
                onClick={async () => {
                  if (isApplied) {
                    setApplied((list) => list.filter((id) => id !== v.voucherId));
                    onRemove(v.voucherId);
                    return;
                  }
                  try {
                    await onApply(v.voucherId);
                    setApplied((list) => [...list, v.voucherId]);
                  } catch {
                    // lỗi (không đủ điều kiện…) hiện ở đầu trang
                  }
                }}
                className={
                  isApplied
                    ? "flex items-center gap-2 rounded-full border border-ink bg-accent px-3 py-1.5 text-sm"
                    : "flex items-center gap-2 rounded-full border border-border px-3 py-1.5 text-sm hover:bg-muted"
                }
              >
                <Ticket className="size-4" />
                {v.voucherName}
                {isApplied ? <span aria-hidden>×</span> : null}
              </button>
            </li>
          );
        })}
      </ul>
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
