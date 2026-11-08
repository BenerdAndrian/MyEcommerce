"use client";

import { RefreshCw } from "lucide-react";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { formatMoney } from "@/lib/format";
import type { PackingAction, Rate, ShipmentManagement } from "./packing-api";
import { LabelStatus, canBuyLabel, canVoidLabel, uniqueRates } from "./packing-status";

export type PackingRun = (action: PackingAction, done?: string) => Promise<ShipmentManagement | void | false>;

// Lấy giá → chọn giá → mua nhãn (tạo vận đơn thật ở hãng, có phí) và đối soát khi lần mua trước chưa rõ kết quả.
// Dùng chung cho kiện giao của đơn (trang đóng gói) và kiện của đổi / trả (cùng endpoint packing theo shipmentId).
// allowVoid: nút hủy nhãn (chỉ trang đóng gói đơn; đổi / trả có thao tác hủy riêng).
export function ShipmentLabelPanel({
  shipmentId,
  shipment,
  pending,
  run,
  allowVoid = false,
}: {
  shipmentId: number;
  shipment: { packingStatus: number; labelPurchaseStatus: number };
  pending: boolean;
  run: PackingRun;
  allowVoid?: boolean;
}) {
  const [rates, setRates] = useState<ShipmentManagement | null>(null);
  const [selected, setSelected] = useState<string | null>(null);
  const rateList = uniqueRates(rates?.availableRates?.rates ?? []);

  return (
    <>
      {canBuyLabel(shipment) ? (
        <div className="space-y-3 border-t border-border pt-4">
          <div className="flex flex-wrap gap-2">
            <Button
              variant="outline"
              disabled={pending}
              onClick={async () => {
                const result = await run({ kind: "rates", shipmentId });
                if (result) {
                  setRates(result);
                  setSelected(null);
                }
              }}
            >
              <RefreshCw /> Lấy giá vận chuyển
            </Button>
          </div>
          {rates?.availableRates?.addressRejected ? <Alert tone="danger" title="Hãng không nhận địa chỉ giao này." /> : null}
          {rates && rateList.length === 0 && !rates.availableRates?.addressRejected ? (
            <p className="text-sm text-muted-foreground">Không có giá phù hợp.</p>
          ) : null}
          <ul className="space-y-2">
            {rateList.map((rate) => (
              <RateRow
                key={rate.rateId}
                name={`rate-${shipmentId}`}
                rate={rate}
                checked={selected === rate.rateId}
                onSelect={async () => {
                  if (await run({ kind: "selectRate", shipmentId, rateId: rate.rateId })) setSelected(rate.rateId);
                }}
              />
            ))}
          </ul>
          {selected ? (
            <ConfirmButton
              size="md"
              confirmLabel="Mua nhãn (tạo vận đơn ở hãng, có phí)"
              loading={pending}
              onConfirm={async () => {
                if (await run({ kind: "buyLabel", shipmentId, rateId: selected }, "Đã mua nhãn.")) setRates(null);
              }}
            >
              Mua nhãn
            </ConfirmButton>
          ) : null}
        </div>
      ) : null}

      {allowVoid && canVoidLabel(shipment) ? (
        <div className="flex flex-wrap items-center gap-3 border-t border-border pt-4">
          <p className="text-sm text-muted-foreground">Hãng chưa lấy hàng? Hủy nhãn để đặt lại hoặc đổi hãng.</p>
          <ConfirmButton
            size="md"
            confirmLabel="Hủy nhãn ở hãng (kiện về đã đóng gói)"
            loading={pending}
            onConfirm={async () => {
              await run({ kind: "voidLabel", shipmentId }, "Đã hủy nhãn.");
            }}
          >
            Hủy nhãn
          </ConfirmButton>
        </div>
      ) : null}

      {shipment.labelPurchaseStatus === LabelStatus.InProgress ? (
        <div className="flex flex-wrap items-center gap-3 border-t border-border pt-4">
          <p className="text-sm">Lần mua nhãn trước chưa rõ kết quả. Đối soát với hãng (sau ít phút) trước khi mua lại.</p>
          <Button
            variant="outline"
            disabled={pending}
            onClick={() => run({ kind: "reconcile", shipmentId }, "Đã đối soát với hãng.")}
          >
            Đối soát nhãn
          </Button>
        </div>
      ) : null}
    </>
  );
}

function RateRow({
  name,
  rate,
  checked,
  onSelect,
}: {
  name: string;
  rate: Rate;
  checked: boolean;
  onSelect: () => void;
}) {
  return (
    <li>
      <label className="flex cursor-pointer items-center justify-between gap-3 rounded-xl border border-border p-3 text-sm has-[:checked]:border-ink">
        <span className="flex items-center gap-2">
          <input type="radio" name={name} checked={checked} onChange={onSelect} />
          <span>
            <span className="font-medium">{rate.carrier}</span> · {rate.service}
            {rate.deliveryDays ? <span className="text-muted-foreground"> · {rate.deliveryDays} ngày</span> : null}
          </span>
        </span>
        <span className="font-semibold">{formatMoney(rate.rate, rate.currency)}</span>
      </label>
    </li>
  );
}
