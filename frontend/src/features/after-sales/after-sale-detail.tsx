"use client";

import { AfterSalePhotos } from "./after-sale-photos";
import { ArrowLeft } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { ProductImage } from "@/features/catalog/product-image";
import { OrderRefunds } from "@/features/orders/order-refunds";
import { useMyOrder } from "@/features/orders/orders-api";
import { PAYMENT_STATUS } from "@/features/orders/payment-status";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime, formatMoney } from "@/lib/format";
import {
  AFTER_SALE_TYPE,
  afterSaleActions,
  exchangeTargetText,
  AfterSaleType,
  INSPECTION_STATUS,
  PAYMENT_PURPOSE_LABEL,
  paymentBreakdown,
  reasonLabel,
  REQUEST_STATUS,
  RETURN_METHOD_LABEL,
  SHIPMENT_PURPOSE_LABEL,
} from "./after-sale-rules";
import { useAfterSale, useAfterSaleAction, useAfterSaleLogistics, type AfterSaleLogistics } from "./after-sales-api";

// Chi tiết một yêu cầu đổi / trả: trạng thái, sản phẩm, kết quả kiểm hàng, vận đơn, khoản cần thanh toán,
// hành động của khách (hủy khi chờ duyệt, khai mã vận đơn tự gửi, thanh toán)
export function AfterSaleDetailView({ id }: { id: number }) {
  const detail = useAfterSale(id);
  const logistics = useAfterSaleLogistics(id);
  const order = useMyOrder(detail.data?.orderId ?? 0, { enabled: detail.data !== undefined });
  const action = useAfterSaleAction(id);

  if (detail.isPending) return <Skeleton className="h-96" />;
  if (detail.isError) return <Alert tone="danger" title={errorMessage(detail.error)} />;

  const d = detail.data;
  const currency = order.data?.currency ?? "VND";
  const item =
    order.data?.orderItems.find((x) => x.orderItemID === d.afterSaleItems?.orderItemId) ??
    order.data?.orderItems.find((x) => x.productVariantID === d.afterSaleItems?.productVariantId);
  const quantity = d.afterSaleItems?.returnQuantity ?? d.afterSaleExchangeItems?.exchangeQuantity ?? 0;
  const actions = afterSaleActions({
    status: d.afterSaleRequestStatus,
    returnMethod: d.returnMethod,
    handedOverAt: logistics.data?.returnHandedOverAt ?? null,
    selfShipTrackingCode: logistics.data?.selfShipTrackingCode ?? null,
    payments: logistics.data?.payments ?? [],
  });

  return (
    <div className="space-y-6">
      <Link
        href="/account/returns"
        className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground"
      >
        <ArrowLeft className="size-4" /> Đổi / trả
      </Link>
      <header className="flex flex-wrap items-end justify-between gap-4">
        <div className="space-y-2">
          <p className="eyebrow">
            {AFTER_SALE_TYPE[d.afterSaleType]} · Đơn{" "}
            <Link href={`/account/orders/${d.orderId}`} className="underline-offset-4 hover:underline">
              #{d.orderId}
            </Link>
          </p>
          <h1 className="display text-4xl">Yêu cầu #{d.afterSaleId}</h1>
          <p className="text-sm text-muted-foreground">Gửi lúc {formatDateTime(d.requestedAt)}</p>
        </div>
        <StatusBadge value={d.afterSaleRequestStatus} map={REQUEST_STATUS} />
      </header>

      {d.resolutionNote ? (
        <Alert tone="info" title="Phản hồi của shop">
          {d.resolutionNote}
        </Alert>
      ) : null}
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}

      <section className="space-y-4 rounded-2xl border border-border bg-card p-5">
        {item ? (
          <div className="flex gap-4">
            <ProductImage
              src={item.imageUrl}
              alt={item.productName}
              sizes="64px"
              className="size-16 shrink-0 rounded-xl"
            />
            <div className="text-sm">
              <p className="font-semibold">{item.productName}</p>
              <p className="text-muted-foreground">
                {(item.optionValues ?? []).map((v) => v.value).join(" · ") || item.sku} · SL {quantity}
              </p>
            </div>
          </div>
        ) : null}
        {d.afterSaleExchangeItems ? (
          <p className="text-sm">Đổi sang: {exchangeTargetText(d.afterSaleExchangeItems)}</p>
        ) : null}
        <dl className="grid gap-2 text-sm sm:grid-cols-2">
          <Info
            label="Lý do"
            value={reasonLabel(
              d.afterSaleType,
              d.afterSaleType === AfterSaleType.Return ? d.returnReason : d.exchangeReason,
            )}
          />
          <Info label="Cách gửi trả" value={RETURN_METHOD_LABEL[d.returnMethod]} />
          <div className="flex justify-between gap-4">
            <dt className="text-muted-foreground">Kiểm hàng</dt>
            <dd>
              <StatusBadge value={d.inspectionStatus} map={INSPECTION_STATUS} />
            </dd>
          </div>
          {d.inspectedAt ? <Info label="Kiểm lúc" value={formatDateTime(d.inspectedAt)} /> : null}
        </dl>
        {d.inspectionNote ? <p className="text-sm">Ghi chú kiểm hàng: {d.inspectionNote}</p> : null}
        {d.note ? <p className="text-sm text-muted-foreground">Bạn ghi: {d.note}</p> : null}
        <AfterSalePhotos urls={d.imageUrls} title="Ảnh bạn đã gửi" />
        {actions.cancel ? (
          <Button
            variant="outline"
            loading={action.isPending && action.variables?.kind === "cancel"}
            onClick={() => {
              if (window.confirm("Hủy yêu cầu đổi / trả này?")) action.mutate({ kind: "cancel" });
            }}
          >
            Hủy yêu cầu
          </Button>
        ) : null}
      </section>

      {logistics.data ? (
        <LogisticsSection
          data={logistics.data}
          currency={currency}
          canSubmitSelfShip={actions.submitSelfShip}
          canPay={actions.pay}
          action={action}
        />
      ) : null}

      <OrderRefunds orderId={d.orderId} afterSaleId={d.afterSaleId} />
    </div>
  );
}

function LogisticsSection({
  data,
  currency,
  canSubmitSelfShip,
  canPay,
  action,
}: {
  data: AfterSaleLogistics;
  currency: string;
  canSubmitSelfShip: boolean;
  canPay: boolean;
  action: ReturnType<typeof useAfterSaleAction>;
}) {
  const [carrier, setCarrier] = useState("");
  const [tracking, setTracking] = useState("");

  return (
    <section className="space-y-4 rounded-2xl border border-border bg-card p-5">
      <p className="eyebrow">Vận chuyển và thanh toán</p>
      <dl className="grid gap-2 text-sm sm:grid-cols-2">
        {data.returnHandoverDeadline ? (
          <Info label="Hạn gửi hàng trả" value={formatDateTime(data.returnHandoverDeadline)} />
        ) : null}
        {data.returnHandedOverAt ? <Info label="Đã bàn giao" value={formatDateTime(data.returnHandedOverAt)} /> : null}
        {data.returnReceivedAt ? <Info label="Kho đã nhận" value={formatDateTime(data.returnReceivedAt)} /> : null}
        {data.customerPaysReturnShipping && data.returnShippingQuote !== null ? (
          <Info label="Phí gửi trả (bạn chịu)" value={formatMoney(data.returnShippingQuote, currency)} />
        ) : null}
        {data.priceGapAmount ? (
          <Info label="Chênh lệch giá" value={formatMoney(data.priceGapAmount, currency)} />
        ) : null}
        {data.selfShipTrackingCode ? (
          <Info label="Bạn đã gửi" value={`${data.selfShipCarrier ?? ""} ${data.selfShipTrackingCode}`.trim()} />
        ) : null}
        {data.completedAt ? <Info label="Hoàn tất" value={formatDateTime(data.completedAt)} /> : null}
      </dl>

      {data.shipments.length > 0 ? (
        <ul className="space-y-2 text-sm">
          {data.shipments.map((s) => (
            <li key={s.shipmentId} className="flex flex-wrap justify-between gap-2 rounded-xl bg-muted p-3">
              <span>{SHIPMENT_PURPOSE_LABEL[s.purpose] ?? "Vận đơn"}</span>
              <span className="text-muted-foreground">
                {[s.carrier, s.trackingCode].filter(Boolean).join(" · ") || "Chưa có mã vận đơn"}
              </span>
            </li>
          ))}
        </ul>
      ) : null}

      {data.payments.length > 0 ? (
        <ul className="space-y-2 text-sm">
          {data.payments.map((p) => (
            <li key={p.paymentId} className="space-y-1">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span>{PAYMENT_PURPOSE_LABEL[p.purpose] ?? "Khoản thanh toán"}</span>
                <span className="flex items-center gap-2">
                  <span className="font-bold tabular-nums">{formatMoney(p.amount, currency)}</span>
                  <StatusBadge value={p.status} map={PAYMENT_STATUS} />
                </span>
              </div>
              {paymentBreakdown(p.paymentId, data.chargeLines ?? []).map((line) => (
                <p key={line.label} className="flex justify-between pl-3 text-xs text-muted-foreground">
                  <span>{line.label}</span>
                  <span className="tabular-nums">{formatMoney(line.amount, currency)}</span>
                </p>
              ))}
            </li>
          ))}
        </ul>
      ) : null}
      {canPay ? (
        <Button
          loading={action.isPending && action.variables?.kind === "pay"}
          onClick={() => action.mutate({ kind: "pay" })}
        >
          Thanh toán qua VNPay
        </Button>
      ) : null}

      {canSubmitSelfShip ? (
        <div className="max-w-md space-y-2">
          <p className="text-sm font-semibold">Đã gửi hàng? Khai mã vận đơn để kho theo dõi</p>
          <Input
            aria-label="Hãng vận chuyển"
            placeholder="Hãng vận chuyển (vd. GHN, Viettel Post)"
            value={carrier}
            onChange={(e) => setCarrier(e.target.value)}
          />
          <Input
            aria-label="Mã vận đơn"
            placeholder="Mã vận đơn"
            value={tracking}
            onChange={(e) => setTracking(e.target.value)}
          />
          <Button
            disabled={!carrier.trim() || !tracking.trim()}
            loading={action.isPending && action.variables?.kind === "self-ship"}
            onClick={() => action.mutate({ kind: "self-ship", carrier: carrier.trim(), trackingCode: tracking.trim() })}
          >
            Gửi mã vận đơn
          </Button>
        </div>
      ) : null}
    </section>
  );
}

function Info({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex justify-between gap-4">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="text-right">{value}</dd>
    </div>
  );
}
