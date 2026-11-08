"use client";

import { ArrowLeft, Combine, ExternalLink, Plus, ScanLine, Scissors, Split, Trash2 } from "lucide-react";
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
import { usePackingAction, usePackingDetail, useShipment, type Parcel } from "./packing-api";
import { CarrierTrackingPanel } from "./carrier-tracking-panel";
import { FailedDeliveryPanel } from "./failed-delivery-panel";
import { mergeBlocker, splitParcelItems, splitShipmentBody } from "./parcel-split-rules";
import {
  LABEL_STATUS,
  SHIPMENT_STATUS,
  WAREHOUSE_ORDER_STATUS,
  itemScanLabel,
  parcelScanBadge,
  shipmentEditable,
} from "./packing-status";
import { ShipmentLabelPanel, type PackingRun as Run } from "./shipment-label-panel";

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
      {/* Lô giao không thành công (trạng thái kho 15) hoặc đơn đã hủy / hoàn (≥ 9: xem lại nhật ký xử lý) */}
      {data.status === 15 || data.status >= 9 ? (
        <FailedDeliveryPanel orderId={orderId} warehouseId={warehouseId} />
      ) : null}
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
  // Kiện đang chọn để gộp / tách sang lô riêng
  const [selected, setSelected] = useState<number[]>([]);
  const [selectError, setSelectError] = useState<string | null>(null);

  if (shipment.isPending) return <Skeleton className="h-48" />;
  if (shipment.isError) return <Alert tone="danger" title={errorMessage(shipment.error)} />;

  const data = shipment.data;
  const editable = shipmentEditable(data);
  const allScanned = data.parcels.every((parcel) => parcel.scanComplete);
  const toggleSelected = (parcelId: number) =>
    setSelected((current) =>
      current.includes(parcelId) ? current.filter((id) => id !== parcelId) : [...current, parcelId],
    );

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
        {data.trackingNumber ? (
          <CarrierTrackingPanel orderId={orderId} warehouseId={warehouseId} shipmentId={shipmentId} />
        ) : null}

        <div className="grid gap-3 lg:grid-cols-2">
          {data.parcels.map((parcel) => (
            <ParcelCard
              key={parcel.parcelId}
              shipmentId={shipmentId}
              parcel={parcel}
              scanRequired={data.scanRequired}
              editable={editable}
              pending={pending}
              run={run}
              selected={selected.includes(parcel.parcelId)}
              onToggleSelected={editable && data.parcels.length > 1 ? () => toggleSelected(parcel.parcelId) : undefined}
            />
          ))}
        </div>
        {editable && data.parcels.length > 1 ? (
          <div className="flex flex-wrap items-center gap-2 rounded-xl bg-muted/50 p-3 text-sm">
            <span className="text-muted-foreground">Đã chọn {selected.length} kiện:</span>
            <Button
              size="sm"
              variant="outline"
              disabled={pending}
              onClick={async () => {
                const blocker = mergeBlocker(data.parcels, selected);
                setSelectError(blocker);
                if (blocker) return;
                if (await run({ kind: "mergeParcels", shipmentId, parcelIds: selected }, "Đã gộp kiện."))
                  setSelected([]);
              }}
            >
              <Combine /> Gộp kiện
            </Button>
            <Button
              size="sm"
              variant="outline"
              disabled={pending}
              onClick={async () => {
                const body = splitShipmentBody(data.parcels, selected);
                if ("error" in body) return setSelectError(body.error);
                setSelectError(null);
                if (
                  await run({ kind: "splitShipment", shipmentId, parcels: body.parcels }, "Đã tách sang lô giao riêng.")
                )
                  setSelected([]);
              }}
            >
              <Split /> Tách sang lô giao riêng
            </Button>
            {selectError ? <span className="w-full text-xs text-danger">{selectError}</span> : null}
          </div>
        ) : null}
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
            <ConfirmButton
              loading={pending}
              confirmLabel="Xác nhận xóa lô (hàng về danh sách chưa gói)"
              onConfirm={async () => {
                await run({ kind: "deleteShipment", shipmentId }, "Đã xóa lô giao.");
              }}
            >
              <Trash2 /> Xóa lô
            </ConfirmButton>
            <Button
              disabled={pending || data.parcels.length === 0 || (data.scanRequired && !allScanned)}
              onClick={() => run({ kind: "confirm", shipmentId }, "Đã xác nhận đóng gói.")}
            >
              Xác nhận đóng gói
            </Button>
            {data.scanRequired && !allScanned ? (
              <p className="text-xs text-muted-foreground">
                Shop bắt buộc quét: cần quét đủ mã mọi kiện trước khi xác nhận.
              </p>
            ) : null}
          </div>
        ) : null}

        <ShipmentLabelPanel shipmentId={shipmentId} shipment={data} pending={pending} run={run} allowVoid />
      </CardContent>
    </Card>
  );
}

function ParcelCard({
  shipmentId,
  parcel,
  scanRequired,
  editable,
  pending,
  run,
  selected,
  onToggleSelected,
}: {
  shipmentId: number;
  parcel: Parcel;
  scanRequired: boolean;
  editable: boolean;
  pending: boolean;
  run: Run;
  selected: boolean;
  onToggleSelected?: () => void;
}) {
  const [splitting, setSplitting] = useState(false);
  const [splitQty, setSplitQty] = useState<Record<number, number>>({});
  const [splitError, setSplitError] = useState<string | null>(null);
  const [code, setCode] = useState("");
  const [scanQty, setScanQty] = useState("1");
  const [editingSpec, setEditingSpec] = useState(false);
  const spec = parcel.finalSpec;
  const [weight, setWeight] = useState(String(spec.totalWeight));
  const [length, setLength] = useState(String(spec.length));
  const [width, setWidth] = useState(String(spec.width));
  const [height, setHeight] = useState(String(spec.height));
  const scanBadge = parcelScanBadge(parcel, scanRequired);
  // Mở form với kích thước hiện tại của kiện (có thể vừa đổi sau "dùng quy cách mặc định")
  const openSpecEditor = () => {
    setWeight(String(spec.totalWeight));
    setLength(String(spec.length));
    setWidth(String(spec.width));
    setHeight(String(spec.height));
    setEditingSpec(true);
  };
  const resetSpec = async () => {
    const ok = await run({ kind: "resetSpec", shipmentId, parcelId: parcel.parcelId }, "Đã dùng quy cách đóng gói mặc định.");
    if (ok !== false) setEditingSpec(false);
  };

  return (
    <div className="space-y-3 rounded-xl border border-border p-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <label className="flex items-center gap-2 font-medium">
          {onToggleSelected ? (
            <input
              type="checkbox"
              className="size-4 accent-[var(--ink)]"
              checked={selected}
              onChange={onToggleSelected}
              aria-label={`Chọn kiện ${parcel.parcelNumber}`}
            />
          ) : null}
          Kiện hàng {parcel.parcelNumber}
        </label>
        <div className="flex flex-wrap gap-1">
          {scanBadge ? <Badge tone={scanBadge.tone}>{scanBadge.label}</Badge> : null}
          {parcel.isOversized ? <Badge tone="warning">Cồng kềnh</Badge> : null}
          {parcel.isManuallyAdjusted ? <Badge tone="info">Đã sửa kích thước</Badge> : null}
        </div>
      </div>
      {parcel.warnings.map((warning) => (
        <Alert key={warning.code} tone={warning.severity === "Error" ? "danger" : "warning"} title={warning.message} />
      ))}
      <ul className="space-y-1 text-sm">
        {parcel.items.map((item) => {
          const scan = itemScanLabel(item, scanRequired);
          return (
            <li key={`${item.orderItemId}-${item.productVariantId}`} className="flex justify-between gap-2">
              <span>
                {item.productName ?? item.sku}
                <span className="font-mono text-xs text-muted-foreground"> {item.sku}</span>
              </span>
              <span className="text-right">
                <span className="font-medium">× {formatNumber(item.quantity)}</span>
                {scan ? (
                  <span className={`block text-xs ${scan.done ? "text-success" : "text-muted-foreground"}`}>
                    {scan.text}
                  </span>
                ) : null}
              </span>
            </li>
          );
        })}
      </ul>
      <p className="text-xs text-muted-foreground">
        {formatNumber(spec.totalWeight)} g · {formatNumber(spec.length)}×{formatNumber(spec.width)}×
        {formatNumber(spec.height)} cm
      </p>
      {parcel.codAmount ? (
        <p className="text-sm">
          Thu hộ khi giao: <span className="font-medium">{formatMoney(parcel.codAmount, "VND")}</span>
        </p>
      ) : null}

      {editable && parcel.totalItemQuantity > 1 ? (
        splitting ? (
          <form
            className="space-y-2 rounded-lg bg-muted p-2 text-sm"
            onSubmit={async (event) => {
              event.preventDefault();
              const body = splitParcelItems(parcel, splitQty);
              if ("error" in body) return setSplitError(body.error);
              setSplitError(null);
              if (
                await run(
                  { kind: "splitParcel", shipmentId, parcelId: parcel.parcelId, items: body.items },
                  "Đã tách kiện.",
                )
              ) {
                setSplitting(false);
                setSplitQty({});
              }
            }}
          >
            <p className="font-medium">Chuyển sang kiện mới</p>
            {parcel.items.map((item) => (
              <label key={item.productVariantId} className="flex items-center justify-between gap-2">
                <span className="min-w-0 truncate">{item.productName ?? item.sku}</span>
                <Input
                  aria-label={`Số lượng chuyển ${item.productName ?? item.sku}`}
                  inputMode="numeric"
                  className="w-20 text-right"
                  placeholder={`/${item.quantity}`}
                  value={splitQty[item.productVariantId] ?? ""}
                  onChange={(e) =>
                    setSplitQty((current) => ({
                      ...current,
                      [item.productVariantId]: Number(e.target.value.replace(/\D/g, "")),
                    }))
                  }
                />
              </label>
            ))}
            {splitError ? <p className="text-xs text-danger">{splitError}</p> : null}
            <div className="flex gap-2">
              <Button type="submit" size="sm" disabled={pending}>
                Tách
              </Button>
              <Button type="button" size="sm" variant="ghost" onClick={() => setSplitting(false)}>
                Hủy
              </Button>
            </div>
          </form>
        ) : (
          <Button size="sm" variant="ghost" onClick={() => setSplitting(true)}>
            <Scissors /> Tách kiện
          </Button>
        )
      ) : null}

      {editable ? (
        <>
          <form
            className="flex gap-2"
            onSubmit={async (event) => {
              event.preventDefault();
              const quantity = Number(scanQty);
              if (!code.trim() || !(quantity >= 1)) return;
              // Một lần quét + số lượng (vd. 10 gói cùng mã); backend chặn quét vượt số cần gói
              const ok = await run({ kind: "scan", shipmentId, parcelId: parcel.parcelId, code: code.trim(), quantity });
              if (ok !== false) {
                setCode("");
                setScanQty("1");
              }
            }}
          >
            <Input
              aria-label="Quét mã"
              placeholder="Quét mã vạch / SKU"
              value={code}
              onChange={(e) => setCode(e.target.value)}
            />
            <Input
              aria-label="Số lượng quét"
              inputMode="numeric"
              className="w-16 text-right"
              value={scanQty}
              onChange={(e) => setScanQty(e.target.value.replace(/\D/g, ""))}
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
              <div className="flex flex-wrap gap-2">
                <Button type="submit" size="sm" disabled={pending}>
                  Lưu
                </Button>
                <Button type="button" variant="outline" size="sm" disabled={pending} onClick={resetSpec}>
                  Dùng quy cách mặc định
                </Button>
                <Button type="button" variant="ghost" size="sm" onClick={() => setEditingSpec(false)}>
                  Hủy
                </Button>
              </div>
            </form>
          ) : (
            <div className="flex flex-wrap gap-1">
              <Button variant="ghost" size="sm" onClick={openSpecEditor}>
                Sửa kích thước thật
              </Button>
              {parcel.isManuallyAdjusted || parcel.warnings.length > 0 ? (
                <Button variant="ghost" size="sm" disabled={pending} onClick={resetSpec}>
                  Dùng quy cách mặc định
                </Button>
              ) : null}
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
