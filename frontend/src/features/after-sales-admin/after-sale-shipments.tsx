"use client";

import { useQueryClient } from "@tanstack/react-query";
import { ExternalLink } from "lucide-react";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Input, Label, Textarea } from "@/components/ui/input";
import { usePackingAction, useShipment } from "@/features/fulfillment/packing-api";
import { LABEL_STATUS, LabelStatus, SHIPMENT_STATUS } from "@/features/fulfillment/packing-status";
import { ShipmentLabelPanel, type PackingRun } from "@/features/fulfillment/shipment-label-panel";
import { PAYMENT_STATUS } from "@/features/orders/payment-status";
import { useMyWarehouses, warehouseLabel } from "@/features/warehouses/warehouse-api";
import { CarrierTrackingPanel } from "@/features/fulfillment/carrier-tracking-panel";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime, formatMoney } from "@/lib/format";
import type { AfterSaleRun } from "./admin-after-sale-detail";
import {
  ADMIN_PAYMENT_PURPOSE,
  ADMIN_SHIPMENT_PURPOSE,
  canVoidLabel,
  NOTE_MAX,
  ShipmentPurpose,
  type adminAfterSaleActions,
} from "./after-sale-admin-rules";
import type { AdminAfterSaleLogistics } from "./after-sales-admin-api";

type Actions = ReturnType<typeof adminAfterSaleActions>;
type LogisticsShipment = AdminAfterSaleLogistics["shipments"][number];

// Vận đơn của yêu cầu (trả về kho / hàng đổi / gửi trả lại) + khoản khách phải trả + bước tạo vận đơn tiếp theo.
// Mua nhãn dùng chung endpoint packing theo shipmentId (kiện đổi / trả được ước tính sẵn từ quy cách đóng gói).
export function ShipmentsSection({
  logistics,
  actions,
  isAdmin,
  currency,
  pending,
  run,
}: {
  logistics: AdminAfterSaleLogistics;
  actions: Actions;
  // Hủy nhãn + duyệt phí nhãn vượt chỉ Admin (nhân viên kho vẫn lấy giá / mua / in nhãn)
  isAdmin: boolean;
  // Tiền tệ của đơn gốc (khoản thu after-sale tính theo tiền tệ đơn)
  currency: string;
  pending: boolean;
  run: AfterSaleRun;
}) {
  const hasMoney =
    logistics.payments.length > 0 ||
    logistics.priceGapAmount !== null ||
    logistics.sendBackShippingAmount !== null ||
    logistics.returnShippingQuote !== null;
  const nextStep = actions.replacement || actions.quoteSendBack || actions.sendBack;
  if (logistics.shipments.length === 0 && !hasMoney && !nextStep) return null;

  return (
    <Card>
      <CardHeader>
        <CardTitle>Vận đơn và khoản thu</CardTitle>
      </CardHeader>
      <CardContent className="space-y-4 text-sm">
        {hasMoney ? (
          <dl className="grid gap-2 sm:grid-cols-2">
            {logistics.returnShippingQuote !== null ? (
              <Row
                label={
                  logistics.customerPaysReturnShipping ? "Phí gửi trả (khách chịu, ước tính)" : "Phí gửi trả (ước tính)"
                }
                value={formatMoney(logistics.returnShippingQuote, currency)}
              />
            ) : null}
            {logistics.priceGapAmount !== null ? (
              <Row
                label={
                  logistics.priceGapAmount >= 0 ? "Khách trả thêm (chênh lệch giá)" : "Hoàn khách (chênh lệch giá)"
                }
                value={`${formatMoney(Math.abs(logistics.priceGapAmount), currency)}${logistics.isPriceGapProcessed ? " · đã xử lý" : ""}`}
              />
            ) : null}
            {logistics.exchangeChargeAmount !== null ? (
              <Row label="Khoản thu đổi hàng" value={formatMoney(logistics.exchangeChargeAmount, currency)} />
            ) : null}
            {logistics.sendBackShippingAmount !== null ? (
              <Row label="Phí gửi trả lại hàng" value={formatMoney(logistics.sendBackShippingAmount, currency)} />
            ) : null}
          </dl>
        ) : null}

        {logistics.payments.length > 0 ? (
          <ul className="space-y-2">
            {logistics.payments.map((payment) => (
              <li
                key={payment.paymentId}
                className="flex flex-wrap items-center justify-between gap-2 rounded-xl bg-muted/50 p-3"
              >
                <span>
                  {ADMIN_PAYMENT_PURPOSE[payment.purpose] ?? `Khoản thu ${payment.purpose}`} ·{" "}
                  <span className="font-medium">{formatMoney(payment.amount, currency)}</span>
                  {payment.paidAt ? (
                    <span className="text-muted-foreground"> · {formatDateTime(payment.paidAt)}</span>
                  ) : null}
                </span>
                <StatusBadge value={payment.status} map={PAYMENT_STATUS} />
              </li>
            ))}
          </ul>
        ) : null}

        <div className="flex flex-wrap gap-2">
          {actions.replacement ? (
            <Button
              disabled={pending}
              onClick={() =>
                run({ kind: "replacement" }, "Đã giữ hàng và tạo vận đơn hàng đổi. Lấy giá và mua nhãn bên dưới.")
              }
            >
              Tạo vận đơn hàng đổi
            </Button>
          ) : null}
          {actions.quoteSendBack ? (
            <Button
              variant="outline"
              disabled={pending}
              onClick={() => run({ kind: "quoteSendBack" }, "Đã báo phí gửi trả lại hàng cho khách.")}
            >
              Báo phí gửi trả lại
            </Button>
          ) : null}
          {actions.sendBack ? (
            <Button disabled={pending} onClick={() => run({ kind: "sendBack" }, "Đã tạo vận đơn gửi trả lại hàng.")}>
              Tạo vận đơn gửi trả lại
            </Button>
          ) : null}
        </div>

        <div className="space-y-3">
          {logistics.shipments.map((shipment) => (
            <AfterSaleShipmentCard
              key={shipment.shipmentId}
              shipment={shipment}
              quoteIsFinal={logistics.shippingQuoteIsFinal}
              isAdmin={isAdmin}
              pending={pending}
              run={run}
            />
          ))}
        </div>

        {logistics.shippingVariances.length > 0 ? (
          <div className="space-y-1">
            <p className="font-medium">Chênh lệch phí gửi hàng đổi</p>
            <ul className="space-y-1 text-muted-foreground">
              {logistics.shippingVariances.map((row) => (
                <li key={row.id}>
                  {formatDateTime(row.createdAt)} · thu {formatMoney(row.chargedAmount, currency)} · thực{" "}
                  {formatMoney(row.actualAmount, currency)} · lệch {formatMoney(row.variance, currency)}
                  {row.reason ? ` · ${row.reason}` : ""}
                </li>
              ))}
            </ul>
          </div>
        ) : null}
      </CardContent>
    </Card>
  );
}

function AfterSaleShipmentCard({
  shipment,
  quoteIsFinal,
  isAdmin,
  pending,
  run,
}: {
  shipment: LogisticsShipment;
  quoteIsFinal: boolean;
  isAdmin: boolean;
  pending: boolean;
  run: AfterSaleRun;
}) {
  const queryClient = useQueryClient();
  const detail = useShipment(shipment.orderId, shipment.warehouseId, shipment.shipmentId);
  const packing = usePackingAction(shipment.orderId, shipment.warehouseId);
  const [message, setMessage] = useState<{ tone: "success" | "danger"; text: string } | null>(null);
  const [approving, setApproving] = useState(false);
  const warehouses = useMyWarehouses();

  // Thao tác packing (giá / nhãn / đối soát) → làm mới cả logistics của yêu cầu
  const packingRun: PackingRun = async (input, done) => {
    setMessage(null);
    try {
      const result = await packing.mutateAsync(input);
      if (done) setMessage({ tone: "success", text: done });
      await queryClient.invalidateQueries({ queryKey: ["admin-after-sales"] });
      return result;
    } catch (error) {
      setMessage({ tone: "danger", text: errorMessage(error) });
      return false;
    }
  };

  const labelOpen =
    shipment.labelPurchaseStatus !== LabelStatus.Purchased && shipment.labelPurchaseStatus !== LabelStatus.InProgress;
  // Giá chốt: nhãn hàng đổi đắt hơn ngưỡng → Admin duyệt mức phí tối đa (shop chịu phần vượt)
  const canApproveVariance = isAdmin && quoteIsFinal && shipment.purpose === ShipmentPurpose.Replacement && labelOpen;

  return (
    <div className="space-y-3 rounded-xl border border-border p-4">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <p className="font-medium">{ADMIN_SHIPMENT_PURPOSE[shipment.purpose] ?? "Vận đơn"}</p>
          <p className="text-xs text-muted-foreground">
            {warehouseLabel(warehouses.data, shipment.warehouseId)} · {shipment.parcelCount} kiện
          </p>
        </div>
        <div className="flex flex-wrap gap-1">
          <StatusBadge value={shipment.status} map={SHIPMENT_STATUS} />
          <StatusBadge value={shipment.labelPurchaseStatus} map={LABEL_STATUS} />
        </div>
      </div>
      {shipment.trackingCode ? (
        <div className="flex flex-wrap items-center gap-3">
          <span>
            Vận đơn <span className="font-mono font-medium">{shipment.trackingCode}</span>
            {shipment.carrier ? ` · ${shipment.carrier}` : ""}
          </span>
          {shipment.labelUrl ? (
            <Button asChild variant="outline" size="sm">
              <a href={shipment.labelUrl} target="_blank" rel="noreferrer">
                <ExternalLink /> In nhãn
              </a>
            </Button>
          ) : null}
          {canVoidLabel(shipment, isAdmin) ? (
            <ConfirmButton
              confirmLabel="Gọi hãng hủy nhãn"
              loading={pending}
              onConfirm={async () =>
                void (await run({ kind: "voidLabel", shipmentId: shipment.shipmentId }, "Đã hủy nhãn với hãng."))
              }
            >
              Hủy nhãn
            </ConfirmButton>
          ) : null}
        </div>
      ) : null}
      {shipment.trackingCode ? (
        <CarrierTrackingPanel
          orderId={shipment.orderId}
          warehouseId={shipment.warehouseId}
          shipmentId={shipment.shipmentId}
        />
      ) : null}
      {message ? <Alert tone={message.tone} title={message.text} /> : null}

      {detail.isPending ? <Skeleton className="h-10" /> : null}
      {detail.isError ? <Alert tone="danger" title={errorMessage(detail.error)} /> : null}
      {detail.data ? (
        <ShipmentLabelPanel
          shipmentId={shipment.shipmentId}
          shipment={detail.data}
          pending={packing.isPending}
          run={packingRun}
        />
      ) : null}

      {canApproveVariance && !approving ? (
        <Button variant="link" className="px-0" onClick={() => setApproving(true)}>
          Duyệt phí nhãn vượt giá đã báo khách
        </Button>
      ) : null}
      {canApproveVariance && approving ? (
        <VarianceForm
          shipmentId={shipment.shipmentId}
          pending={pending}
          run={run}
          onClose={() => setApproving(false)}
        />
      ) : null}
    </div>
  );
}

function VarianceForm({
  shipmentId,
  pending,
  run,
  onClose,
}: {
  shipmentId: number;
  pending: boolean;
  run: AfterSaleRun;
  onClose: () => void;
}) {
  const [max, setMax] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);
  return (
    <form
      className="space-y-3 rounded-xl bg-muted/50 p-3"
      onSubmit={async (event) => {
        event.preventDefault();
        const value = Number(max);
        if (!Number.isFinite(value) || value <= 0) return setError("Nhập phí nhãn tối đa lớn hơn 0.");
        setError(null);
        const ok = await run(
          { kind: "approveVariance", shipmentId, maxLabelCost: value, reason: reason.trim() || null },
          "Đã duyệt mức phí nhãn tối đa. Mua nhãn lại.",
        );
        if (ok) onClose();
      }}
    >
      <p className="font-medium">Shop chịu phần phí nhãn vượt giá đã thu của khách</p>
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="space-y-1.5">
        <Label htmlFor={`variance-max-${shipmentId}`}>Phí nhãn tối đa (VND)</Label>
        <Input
          id={`variance-max-${shipmentId}`}
          type="number"
          min={1}
          className="w-48"
          value={max}
          onChange={(e) => setMax(e.target.value)}
        />
      </div>
      <div className="space-y-1.5">
        <Label htmlFor={`variance-reason-${shipmentId}`}>Lý do</Label>
        <Textarea
          id={`variance-reason-${shipmentId}`}
          maxLength={NOTE_MAX}
          value={reason}
          onChange={(e) => setReason(e.target.value)}
        />
      </div>
      <div className="flex gap-2">
        <Button type="submit" loading={pending}>
          Duyệt
        </Button>
        <Button type="button" variant="ghost" onClick={onClose}>
          Thôi
        </Button>
      </div>
    </form>
  );
}

function Row({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex justify-between gap-4">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="font-medium">{value}</dd>
    </div>
  );
}
