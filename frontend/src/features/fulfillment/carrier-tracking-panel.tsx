"use client";

import { RefreshCw } from "lucide-react";
import { useState } from "react";
import { LiveIndicator } from "@/components/common/live-indicator";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { SHIPMENT_EVENT_LABELS, carrierStatusText, trackingIsLive } from "@/features/orders/order-status";
import { useOnNewTrackingEvent } from "@/features/orders/use-live-tracking";
import { useRealtimeLive } from "@/features/realtime/realtime-provider";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime } from "@/lib/format";
import { useRefreshPackingStatus, useShipmentTracking } from "./packing-api";

// Trạng thái bên hãng vận chuyển của một kiện giao trên màn kho: dòng mới nhất (vd. "GHN · Shipper đang tới lấy hàng")
// + hành trình đầy đủ (mở / gập). Dữ liệu do webhook / đối soát của hãng ghi vào; màn tự hỏi lại mỗi 60 s (chấm "Trực
// tiếp") tới khi kiện tới trạng thái cuối; có mốc mới → làm mới luôn trạng thái kiện / đơn trên trang.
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
  const live = tracking.isSuccess && trackingIsLive(events);
  // Kênh realtime (BFF) đang sống: mốc mới tới ngay qua gợi ý "shipment"
  const realtime = useRealtimeLive();
  useOnNewTrackingEvent(latest?.id, useRefreshPackingStatus(orderId, warehouseId, shipmentId));

  return (
    <div className="space-y-2 rounded-xl border border-border p-3 text-sm">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="flex flex-wrap items-center gap-x-1">
          {live ? (
            <LiveIndicator
              className="mr-1"
              title={realtime ? "Cập nhật ngay khi hãng vận chuyển báo" : "Tự cập nhật mỗi 60 giây từ hãng vận chuyển"}
            />
          ) : null}
          <span className="text-muted-foreground">Trạng thái hãng: </span>
          {latest ? (
            <>
              <span className="font-medium">
                {carrierStatusText(latest.description) ?? SHIPMENT_EVENT_LABELS[latest.status]}
              </span>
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
