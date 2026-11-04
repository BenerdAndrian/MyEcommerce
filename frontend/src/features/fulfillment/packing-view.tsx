"use client";

import { ArrowLeft, ExternalLink, Plus, RefreshCw, ScanLine, Trash2 } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { PageHeader, StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Label } from "@/components/ui/input";
import { ProductImage } from "@/features/catalog/product-image";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime, formatMoney, formatNumber } from "@/lib/format";
import {
  usePackingAction,
  usePackingDetail,
  useShipment,
  type PackingAction,
  type Parcel,
  type Rate,
  type ShipmentManagement,
} from "./packing-api";
import {
  LABEL_STATUS,
  LabelStatus,
  SHIPMENT_STATUS,
  WAREHOUSE_ORDER_STATUS,
  canBuyLabel,
  shipmentEditable,
} from "./packing-status";

type Run = (action: PackingAction, done?: string) => Promise<ShipmentManagement | void | false>;

// Đóng gói một đơn tại một kho: hàng được phân bổ (đã gói / còn lại), từng kiện giao với các kiện hàng,
// quét mã, sửa kích thước thật, xác nhận đóng gói → lấy giá → chọn giá → mua nhãn (tạo vận đơn thật ở hãng).
export function PackingView({ orderId, warehouseId }: { orderId: number; warehouseId: number }) {
  const detail = usePackingDetail(orderId, warehouseId);
  const action = usePackingAction(orderId, warehouseId);
  const [message, setMessage] = useState<{ tone: "success" | "danger"; text: string } | null>(null);

  const run: Run = async (input, done) => {
    setMessage(null);
    try {
      const result = await action.mutateAsync(input);
      if (done) setMessage({ tone: "success", text: done });
      return result;
    } catch (error) {
      setMessage({ tone: "danger", text: errorMessage(error) });
      return false;
    }
  };

  if (detail.isPending) return <Skeleton className="h-96" />;
  if (detail.isError) return <Alert tone="danger" title={errorMessage(detail.error)} />;

  const data = detail.data;
  const remaining = data.remainingItems.reduce((sum, item) => sum + item.quantity, 0);
  return (
    <div className="space-y-6">
      <Button asChild variant="link" className="px-0">
        <Link href="/admin/fulfillment">
          <ArrowLeft /> Hàng đợi kho
        </Link>
      </Button>
      <PageHeader
        title={`Đóng gói đơn #${data.orderId}`}
        description={`${data.warehouseName} · ${formatNumber(data.totalQuantity)} sản phẩm`}
        actions={<StatusBadge value={data.status} map={WAREHOUSE_ORDER_STATUS} />}
      />
      {message ? <Alert tone={message.tone} title={message.text} /> : null}
      {data.customerNote ? (
        <Alert tone="info" title="Ghi chú của khách">
          {data.customerNote}
        </Alert>
      ) : null}

      <Card>
        <CardHeader>
          <CardTitle>Hàng cần gói</CardTitle>
        </CardHeader>
        <CardContent>
          <ul className="divide-y divide-border">
            {data.packedItems.map((item) => (
              <li key={`${item.productVariantId}-${item.sku}`} className="flex gap-3 py-3">
                <ProductImage
                  src={item.imageUrl}
                  alt={item.productName}
                  sizes="56px"
                  className="size-14 shrink-0 rounded-lg"
                />
                <div className="min-w-0 flex-1 text-sm">
                  <p className="font-medium">{item.productName}</p>
                  <p className="font-mono text-xs text-muted-foreground">
                    {item.sku}
                    {item.optionValues.length
                      ? ` · ${item.optionValues.map((v) => v.optionValueName).join(" / ")}`
                      : ""}
                  </p>
                  {item.addOns.map((addOn) => (
                    <Badge key={addOn.name} tone="info" className="mr-1">
                      {addOn.name}
                      {addOn.choiceLabel ? `: ${addOn.choiceLabel}` : ""}
                      {addOn.text ? ` “${addOn.text}”` : ""}
                    </Badge>
                  ))}
                  {item.customerNote ? <p className="text-xs">Ghi chú: {item.customerNote}</p> : null}
                </div>
                <div className="text-right text-sm">
                  <p>
                    Đã gói {item.packedQuantity}/{item.allocatedQuantity}
                  </p>
                  {item.remainingQuantity > 0 ? <Badge tone="warning">Còn {item.remainingQuantity}</Badge> : null}
                </div>
              </li>
            ))}
          </ul>
          {remaining > 0 ? (
            <Button
              className="mt-3"
              variant="outline"
              disabled={action.isPending}
              onClick={() => run({ kind: "createShipment" }, "Đã tạo kiện giao mới cho phần hàng còn lại.")}
            >
              <Plus /> Tạo kiện giao cho {remaining} sản phẩm còn lại
            </Button>
          ) : null}
        </CardContent>
      </Card>

      {data.shipments.map((summary, index) => (
        <ShipmentCard
          key={summary.id}
          orderId={orderId}
          warehouseId={warehouseId}
          shipmentId={summary.id}
          index={index + 1}
          remainingItems={data.remainingItems}
          pending={action.isPending}
          run={run}
        />
      ))}
    </div>
  );
}

function ShipmentCard({
  orderId,
  warehouseId,
  shipmentId,
  index,
  remainingItems,
  pending,
  run,
}: {
  orderId: number;
  warehouseId: number;
  shipmentId: number;
  index: number;
  remainingItems: { orderItemId: number; productVariantId: number; quantity: number }[];
  pending: boolean;
  run: Run;
}) {
  const shipment = useShipment(orderId, warehouseId, shipmentId);
  const [rates, setRates] = useState<ShipmentManagement | null>(null);
  const [selected, setSelected] = useState<string | null>(null);

  if (shipment.isPending) return <Skeleton className="h-48" />;
  if (shipment.isError) return <Alert tone="danger" title={errorMessage(shipment.error)} />;

  const data = shipment.data;
  const editable = shipmentEditable(data);
  const allScanned = data.parcels.every((parcel) => parcel.scanComplete);
  const rateList = rates?.availableRates?.rates ?? [];

  return (
    <Card>
      <CardHeader className="flex-row flex-wrap items-start justify-between gap-2">
        <div>
          <CardTitle>Kiện giao {index}</CardTitle>
          <CardDescription>
            Khách chọn: {data.checkoutShippingMethod} · {formatMoney(data.checkoutShippingRate, data.checkoutCurrency)}
          </CardDescription>
        </div>
        <div className="flex flex-wrap gap-1">
          <StatusBadge value={data.status} map={SHIPMENT_STATUS} />
          <StatusBadge value={data.labelPurchaseStatus} map={LABEL_STATUS} />
        </div>
      </CardHeader>
      <CardContent className="space-y-4">
        {data.trackingNumber ? (
          <div className="flex flex-wrap items-center gap-3 rounded-xl bg-muted/50 p-3 text-sm">
            <span>
              Vận đơn <span className="font-mono font-medium">{data.trackingNumber}</span>
              {data.shippingProvider ? ` · ${data.shippingProvider}` : ""}
              {data.labelPurchasedAt ? ` · ${formatDateTime(data.labelPurchasedAt)}` : ""}
            </span>
            {data.labelUrl ? (
              <Button asChild variant="outline" size="sm">
                <a href={data.labelUrl} target="_blank" rel="noreferrer">
                  <ExternalLink /> In nhãn
                </a>
              </Button>
            ) : null}
          </div>
        ) : null}

        <div className="grid gap-3 lg:grid-cols-2">
          {data.parcels.map((parcel) => (
            <ParcelCard
              key={parcel.parcelId}
              shipmentId={shipmentId}
              parcel={parcel}
              editable={editable}
              pending={pending}
              run={run}
            />
          ))}
        </div>
        {editable && remainingItems.length > 0 ? (
          <Button
            variant="outline"
            disabled={pending}
            onClick={() =>
              run(
                {
                  kind: "createParcel",
                  shipmentId,
                  items: remainingItems.map((item) => ({
                    orderItemId: item.orderItemId,
                    productVariantId: item.productVariantId,
                    quantity: item.quantity,
                  })),
                },
                "Đã thêm kiện hàng với phần hàng còn lại.",
              )
            }
          >
            <Plus /> Thêm kiện hàng (hàng còn lại)
          </Button>
        ) : null}

        {editable ? (
          <div className="flex flex-wrap items-center gap-3 border-t border-border pt-4">
            <Button
              disabled={pending || data.parcels.length === 0}
              onClick={() => run({ kind: "confirm", shipmentId }, "Đã xác nhận đóng gói.")}
            >
              Xác nhận đóng gói
            </Button>
            {!allScanned ? (
              <p className="text-xs text-muted-foreground">Còn kiện chưa quét đủ (cửa hàng có thể bắt buộc quét).</p>
            ) : null}
          </div>
        ) : null}

        {canBuyLabel(data) ? (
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
            {rates?.availableRates?.addressRejected ? (
              <Alert tone="danger" title="Hãng không nhận địa chỉ giao này." />
            ) : null}
            {rates && rateList.length === 0 && !rates.availableRates?.addressRejected ? (
              <p className="text-sm text-muted-foreground">Không có giá phù hợp.</p>
            ) : null}
            <ul className="space-y-2">
              {rateList.map((rate) => (
                <RateRow
                  key={rate.rateId}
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

        {data.labelPurchaseStatus === LabelStatus.InProgress ? (
          <div className="flex flex-wrap items-center gap-3 border-t border-border pt-4">
            <p className="text-sm">
              Lần mua nhãn trước chưa rõ kết quả. Đối soát với hãng (sau ít phút) trước khi mua lại.
            </p>
            <Button
              variant="outline"
              disabled={pending}
              onClick={() => run({ kind: "reconcile", shipmentId }, "Đã đối soát với hãng.")}
            >
              Đối soát nhãn
            </Button>
          </div>
        ) : null}
      </CardContent>
    </Card>
  );
}

function RateRow({ rate, checked, onSelect }: { rate: Rate; checked: boolean; onSelect: () => void }) {
  return (
    <li>
      <label className="flex cursor-pointer items-center justify-between gap-3 rounded-xl border border-border p-3 text-sm has-[:checked]:border-ink">
        <span className="flex items-center gap-2">
          <input type="radio" name="rate" checked={checked} onChange={onSelect} />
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

function ParcelCard({
  shipmentId,
  parcel,
  editable,
  pending,
  run,
}: {
  shipmentId: number;
  parcel: Parcel;
  editable: boolean;
  pending: boolean;
  run: Run;
}) {
  const [code, setCode] = useState("");
  const [editingSpec, setEditingSpec] = useState(false);
  const spec = parcel.finalSpec;
  const [weight, setWeight] = useState(String(spec.totalWeight));
  const [length, setLength] = useState(String(spec.length));
  const [width, setWidth] = useState(String(spec.width));
  const [height, setHeight] = useState(String(spec.height));

  return (
    <div className="space-y-3 rounded-xl border border-border p-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="font-medium">Kiện hàng {parcel.parcelNumber}</p>
        <div className="flex flex-wrap gap-1">
          {parcel.scanComplete ? <Badge tone="success">Đã quét đủ</Badge> : <Badge>Chưa quét đủ</Badge>}
          {parcel.isOversized ? <Badge tone="warning">Cồng kềnh</Badge> : null}
          {parcel.isManuallyAdjusted ? <Badge tone="info">Đã sửa kích thước</Badge> : null}
        </div>
      </div>
      {parcel.warnings.map((warning) => (
        <Alert key={warning.code} tone={warning.severity === "Error" ? "danger" : "warning"} title={warning.message} />
      ))}
      <ul className="space-y-1 text-sm">
        {parcel.items.map((item) => (
          <li key={`${item.orderItemId}-${item.productVariantId}`} className="flex justify-between gap-2">
            <span>
              {item.productName ?? item.sku}
              <span className="font-mono text-xs text-muted-foreground"> {item.sku}</span>
            </span>
            <span className={item.scannedQuantity >= item.quantity ? "text-success" : ""}>
              {item.scannedQuantity}/{item.quantity}
            </span>
          </li>
        ))}
      </ul>
      <p className="text-xs text-muted-foreground">
        {formatNumber(spec.totalWeight)} g · {formatNumber(spec.length)}×{formatNumber(spec.width)}×
        {formatNumber(spec.height)} cm
      </p>

      {editable ? (
        <>
          <form
            className="flex gap-2"
            onSubmit={async (event) => {
              event.preventDefault();
              if (!code.trim()) return;
              if (await run({ kind: "scan", shipmentId, parcelId: parcel.parcelId, code: code.trim(), quantity: 1 }))
                setCode("");
            }}
          >
            <Input
              aria-label="Quét mã"
              placeholder="Quét mã vạch / SKU"
              value={code}
              onChange={(e) => setCode(e.target.value)}
            />
            <Button type="submit" variant="outline" size="icon" aria-label="Quét" disabled={pending}>
              <ScanLine />
            </Button>
          </form>
          {editingSpec ? (
            <form
              className="space-y-2"
              onSubmit={async (event) => {
                event.preventDefault();
                const values = [weight, length, width, height].map(Number);
                if (values.some((value) => !(value > 0))) return;
                const ok = await run(
                  {
                    kind: "spec",
                    shipmentId,
                    parcelId: parcel.parcelId,
                    weight: values[0],
                    length: values[1],
                    width: values[2],
                    height: values[3],
                  },
                  "Đã lưu kích thước thật.",
                );
                if (ok !== false) setEditingSpec(false);
              }}
            >
              <div className="grid grid-cols-4 gap-2">
                {(
                  [
                    ["Cân (g)", weight, setWeight],
                    ["Dài", length, setLength],
                    ["Rộng", width, setWidth],
                    ["Cao", height, setHeight],
                  ] as const
                ).map(([label, value, set]) => (
                  <div key={label} className="space-y-1">
                    <Label className="text-xs">{label}</Label>
                    <Input type="number" min={0} value={value} onChange={(e) => set(e.target.value)} />
                  </div>
                ))}
              </div>
              <div className="flex gap-2">
                <Button type="submit" size="sm" disabled={pending}>
                  Lưu
                </Button>
                <Button type="button" variant="ghost" size="sm" onClick={() => setEditingSpec(false)}>
                  Hủy
                </Button>
              </div>
            </form>
          ) : (
            <div className="flex flex-wrap gap-1">
              <Button variant="ghost" size="sm" onClick={() => setEditingSpec(true)}>
                Sửa kích thước thật
              </Button>
              <Button
                variant="ghost"
                size="sm"
                disabled={pending}
                onClick={() =>
                  run({ kind: "resetScans", shipmentId, parcelId: parcel.parcelId }, "Đã đặt lại số đã quét.")
                }
              >
                Quét lại
              </Button>
              <ConfirmButton
                disabled={pending}
                onConfirm={async () =>
                  void (await run({ kind: "deleteParcel", shipmentId, parcelId: parcel.parcelId }, "Đã xóa kiện hàng."))
                }
              >
                <Trash2 /> Xóa kiện
              </ConfirmButton>
            </div>
          )}
        </>
      ) : null}
    </div>
  );
}
