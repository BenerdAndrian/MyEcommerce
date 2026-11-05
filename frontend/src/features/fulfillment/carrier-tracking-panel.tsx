"use client";

import { RefreshCw } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { SHIPMENT_EVENT_LABELS, carrierStatusText } from "@/features/orders/order-status";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime } from "@/lib/format";
import { useShipmentTracking } from "./packing-api";

// Trạng thái bên hãng vận chuyển của một kiện giao trên màn kho: dòng mới nhất (vd. "GHN · Shipper đang tới lấy hàng")
// + hành trình đầy đủ (mở / gập). Dữ liệu do webhook / đối soát của hãng ghi vào; màn tự hỏi lại mỗi 60 s.
export function CarrierTrackingPanel({
  orderId,
  warehouseId,
  shipmentId,
}: {
  orderId: number;
  warehouseId: number;
  shipmentId: number;
}) {
  const tracking = useShipmentTracking(orderId, warehouseId, shipmentId, true);
  const [open, setOpen] = useState(false);
  const events = tracking.data ?? [];
  const latest = events[0];

  return (
    <div className="space-y-2 rounded-xl border border-border p-3 text-sm">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p>
          <span className="text-muted-foreground">Trạng thái hãng: </span>
          {latest ? (
            <>
              <span className="font-medium">{carrierStatusText(latest.description) ?? SHIPMENT_EVENT_LABELS[latest.status]}</span>
              <span className="text-muted-foreground"> · {formatDateTime(latest.occuredAt)}</span>
            </>
          ) : tracking.isPending ? (
            "…"
          ) : (
            <span className="text-muted-foreground">chưa có cập nhật từ hãng</span>
          )}
        </p>
        <div className="flex gap-1">
          {events.length > 1 ? (
            <Button variant="link" size="sm" className="px-0" onClick={() => setOpen(!open)} aria-expanded={open}>
              {open ? "Ẩn hành trình" : `Xem hành trình (${events.length})`}
            </Button>
          ) : null}
          <Button
            variant="ghost"
            size="icon"
            aria-label="Tải lại trạng thái hãng"
            disabled={tracking.isFetching}
            onClick={() => void tracking.refetch()}
          >
            <RefreshCw className={cn(tracking.isFetching && "animate-spin")} />
          </Button>
        </div>
      </div>
      {tracking.isError ? <Alert tone="danger" title={errorMessage(tracking.error)} /> : null}
      {open ? (
        <ol className="space-y-2 border-l border-border pl-4">
          {events.map((event) => (
            <li key={event.id}>
              <p className="font-medium">{SHIPMENT_EVENT_LABELS[event.status] ?? `Trạng thái ${event.status}`}</p>
              <p className="text-xs text-muted-foreground">
                {formatDateTime(event.occuredAt)}
                {event.description ? ` · ${carrierStatusText(event.description)}` : ""}
                {event.trackingCode ? ` · ${event.trackingCode}` : ""}
              </p>
            </li>
          ))}
        </ol>
      ) : null}
    </div>
  );
}
