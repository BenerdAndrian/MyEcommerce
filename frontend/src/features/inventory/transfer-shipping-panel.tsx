"use client";

import { Plus, Printer, RefreshCw, Trash2 } from "lucide-react";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime, formatMoney } from "@/lib/format";
import { useTransferShippingAction, type TransferShippingAction } from "./transfer-api";
import { TransferStatus, type StockTransfer } from "./transfer-rules";
import {
  TRANSFER_LABEL_STATUS,
  TRANSFER_PARCEL_STATUS,
  parcelBlocker,
  transferShippingActions,
  type TransferShipping,
} from "./transfer-shipping-rules";

type ParcelInput = { weight: number; length: number; width: number; height: number };
const EMPTY_PARCEL: ParcelInput = { weight: 0, length: 0, width: 0, height: 0 };

// Vận đơn qua hãng của phiếu điều chuyển: trạng thái label, kiện + tracking + in nhãn,
// kho đi lấy giá (ước tính từ quy cách đóng gói hoặc nhập kiện tay) → chọn giá → mua label; đối soát / hủy label.
// Không mua label = vận chuyển nội bộ (xuất kho bình thường).
export function TransferShippingPanel({
  transfer,
  shipping,
  canOperateFrom,
}: {
  transfer: StockTransfer;
  shipping: TransferShipping;
  canOperateFrom: boolean;
}) {
  const action = useTransferShippingAction(transfer.transferId);
  const can = transferShippingActions(transfer, shipping, canOperateFrom);
  const [selected, setSelected] = useState<string | null>(null);
  const [manual, setManual] = useState<ParcelInput[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const run = async (a: TransferShippingAction, done: string) => {
    setError(null);
    setNotice(null);
    try {
      await action.mutateAsync(a);
      setNotice(done);
      return true;
    } catch (e) {
      setError(errorMessage(e));
      return false;
    }
  };

  const quote = async () => {
    if (manual) {
      const blocker = manual.map(parcelBlocker).find((b) => b !== null);
      if (blocker) return setError(blocker);
    }
    if (await run({ kind: "rates", parcels: manual ?? undefined }, "Đã lấy giá.")) setSelected(null);
  };

  const rateOk = selected !== null && shipping.rates.some((r) => r.rateId === selected);

  return (
    <section className="space-y-4 rounded-2xl border border-border bg-card p-4">
      <header className="flex flex-wrap items-center gap-2">
        <h3 className="font-semibold">Vận đơn qua hãng</h3>
        <StatusBadge value={shipping.labelStatus} map={TRANSFER_LABEL_STATUS} />
        {shipping.carrier ? (
          <span>
            {shipping.carrier} · {shipping.service}
            {shipping.rate !== null ? ` · ${formatMoney(shipping.rate, shipping.currency)}` : null}
          </span>
        ) : null}
      </header>
      {transfer.status === TransferStatus.Approved ? (
        <p className="text-xs text-muted-foreground">
          Không mua vận đơn = vận chuyển nội bộ. Đã mua vận đơn thì xuất kho phải đủ số trên phiếu; hãng lấy hàng sẽ tự
          ghi &quot;đã xuất&quot;. Chỉ nhân viên phụ trách kho đi lấy giá / mua vận đơn.
        </p>
      ) : null}
      <dl className="grid grid-cols-2 gap-x-4 gap-y-1 text-xs sm:grid-cols-4">
        <Stamp label="Báo giá" at={shipping.quotedAt} />
        <Stamp label="Mua vận đơn" at={shipping.purchasedAt} />
        <Stamp label="Hãng lấy hàng" at={shipping.pickedUpAt} />
        <Stamp label="Hãng giao xong" at={shipping.deliveredAt} />
      </dl>
      {shipping.lastError ? <Alert tone="warning" title={`Lần gần nhất: ${shipping.lastError}`} /> : null}

      {shipping.parcels.length > 0 ? <ParcelsTable shipping={shipping} /> : null}

      {can.canQuote ? (
        <div className="space-y-3 border-t border-border pt-4">
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              className="size-4 accent-[var(--ink)]"
              checked={manual !== null}
              onChange={(e) => setManual(e.target.checked ? [{ ...EMPTY_PARCEL }] : null)}
            />
            Nhập kiện tay (khi sản phẩm chưa có quy cách đóng gói)
          </label>
          {manual ? <ManualParcels parcels={manual} onChange={setManual} /> : null}
          <Button variant="outline" disabled={action.isPending} onClick={quote}>
            <RefreshCw /> Lấy giá vận chuyển
          </Button>
          {shipping.rates.length > 0 ? (
            <ul className="space-y-2">
              {shipping.rates.map((r) => (
                <li key={r.rateId}>
                  <label className="flex cursor-pointer items-center gap-3 rounded-xl border border-border p-3">
                    <input
                      type="radio"
                      name={`transfer-rate-${transfer.transferId}`}
                      checked={selected === r.rateId}
                      onChange={() => setSelected(r.rateId)}
                    />
                    <span className="flex-1">
                      {r.carrier} · {r.service}
                      {r.deliveryDays !== null ? (
                        <span className="text-muted-foreground"> · ~{r.deliveryDays} ngày</span>
                      ) : null}
                    </span>
                    <span className="font-semibold tabular-nums">{formatMoney(r.rate, r.currency)}</span>
                  </label>
                </li>
              ))}
            </ul>
          ) : shipping.quotedAt ? (
            <p className="text-muted-foreground">Không có giá phù hợp.</p>
          ) : null}
          {can.canBuy && rateOk ? (
            <ConfirmButton
              size="md"
              loading={action.isPending}
              confirmLabel="Mua vận đơn (tạo đơn thật ở hãng, có phí)"
              onConfirm={async () => {
                if (await run({ kind: "buyLabel", rateId: selected }, "Đã mua vận đơn.")) setSelected(null);
              }}
            >
              Mua vận đơn
            </ConfirmButton>
          ) : null}
        </div>
      ) : null}

      {can.canReconcile || can.canVoid ? (
        <div className="flex flex-wrap gap-2 border-t border-border pt-4">
          {can.canReconcile ? (
            <Button
              variant="outline"
              disabled={action.isPending}
              onClick={() => run({ kind: "reconcile" }, "Đã đối soát với hãng.")}
            >
              Đối soát lần mua
            </Button>
          ) : null}
          {can.canVoid ? (
            <ConfirmButton
              loading={action.isPending}
              confirmLabel="Hủy vận đơn ở hãng"
              onConfirm={async () => {
                await run({ kind: "voidLabel" }, "Đã hủy vận đơn.");
              }}
            >
              Hủy vận đơn
            </ConfirmButton>
          ) : null}
        </div>
      ) : null}

      {error ? <Alert tone="danger" title={error} /> : null}
      {notice ? (
        <p role="status" className="text-success">
          {notice}
        </p>
      ) : null}
    </section>
  );
}

function Stamp({ label, at }: { label: string; at: string | null }) {
  return (
    <div>
      <dt className="text-muted-foreground">{label}</dt>
      <dd>{at ? formatDateTime(at) : "—"}</dd>
    </div>
  );
}

function ParcelsTable({ shipping }: { shipping: TransferShipping }) {
  return (
    <div className="overflow-x-auto rounded-xl border border-border">
      <table className="w-full text-xs">
        <thead className="text-left text-muted-foreground">
          <tr className="border-b border-border">
            <th className="p-2 font-medium">Kiện</th>
            <th className="p-2 font-medium">Kích thước</th>
            <th className="p-2 font-medium">Trạng thái</th>
            <th className="p-2 font-medium">Mã vận đơn</th>
            <th className="p-2 font-medium">Nhãn</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-border tabular-nums">
          {shipping.parcels.map((p, i) => (
            <tr key={p.parcelId}>
              <td className="p-2">#{i + 1}</td>
              <td className="p-2">
                {p.weight} g · {p.length}×{p.width}×{p.height} cm
              </td>
              <td className="p-2">
                <StatusBadge value={p.status} map={TRANSFER_PARCEL_STATUS} />
              </td>
              <td className="p-2 font-mono">
                {p.trackingCode ? (
                  p.trackingUrl ? (
                    <a href={p.trackingUrl} target="_blank" rel="noreferrer" className="underline underline-offset-4">
                      {p.trackingCode}
                    </a>
                  ) : (
                    p.trackingCode
                  )
                ) : (
                  "—"
                )}
              </td>
              <td className="p-2">
                {p.labelUrl ? (
                  <a
                    href={p.labelUrl}
                    target="_blank"
                    rel="noreferrer"
                    className="inline-flex items-center gap-1 underline underline-offset-4"
                  >
                    <Printer className="size-3" /> In nhãn
                  </a>
                ) : (
                  "—"
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function ManualParcels({ parcels, onChange }: { parcels: ParcelInput[]; onChange: (p: ParcelInput[]) => void }) {
  const fields: { key: keyof ParcelInput; label: string }[] = [
    { key: "weight", label: "Khối lượng (g)" },
    { key: "length", label: "Dài (cm)" },
    { key: "width", label: "Rộng (cm)" },
    { key: "height", label: "Cao (cm)" },
  ];
  const set = (i: number, key: keyof ParcelInput, value: string) =>
    onChange(parcels.map((p, j) => (j === i ? { ...p, [key]: Number(value.replace(/\D/g, "")) } : p)));

  return (
    <div className="space-y-2">
      {parcels.map((p, i) => (
        <div key={i} className="flex flex-wrap items-end gap-2">
          <span className="w-12 pb-2 text-xs text-muted-foreground">Kiện {i + 1}</span>
          {fields.map((f) => (
            <label key={f.key} className="text-xs">
              <span className="block text-muted-foreground">{f.label}</span>
              <Input
                aria-label={`${f.label} kiện ${i + 1}`}
                inputMode="numeric"
                className="w-24 text-right"
                value={p[f.key] || ""}
                onChange={(e) => set(i, f.key, e.target.value)}
              />
            </label>
          ))}
          {parcels.length > 1 ? (
            <Button
              variant="ghost"
              size="sm"
              aria-label={`Bỏ kiện ${i + 1}`}
              onClick={() => onChange(parcels.filter((_, j) => j !== i))}
            >
              <Trash2 />
            </Button>
          ) : null}
        </div>
      ))}
      <Button variant="ghost" size="sm" onClick={() => onChange([...parcels, { ...EMPTY_PARCEL }])}>
        <Plus /> Thêm kiện
      </Button>
    </div>
  );
}
