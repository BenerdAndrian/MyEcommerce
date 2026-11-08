"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { PagedResult } from "@/features/catalog/types";
import { TRACKING_REFRESH_MS, trackingIsLive } from "@/features/orders/order-status";
import { pollInterval } from "@/features/realtime/realtime-events";
import { useRealtimeLive } from "@/features/realtime/realtime-provider";
import type { TrackingEvent } from "@/features/orders/orders-api";
import { api, type Schemas } from "@/lib/api/client";

// Hàng đợi kho + đóng gói (Admin / nhân viên kho được phân công). Kiện giao (shipment) và kiện hàng (parcel) được lập sẵn
// lúc đặt đơn theo phân bổ kho; ở đây kho kiểm hàng (quét mã), sửa kích thước thật, xác nhận đóng gói, lấy giá và mua nhãn.

export type QueueItem = {
  orderWarehouseId: number;
  orderId: number;
  warehouseId: number;
  warehouseName: string;
  status: number; // OrderWarehouseStatus
  orderStatus: number;
  orderCreatedAt: string;
  receiverName: string;
  shippingProvinceName: string | null;
  totalQuantity: number;
  shipmentCount: number;
  shipmentsWithoutLabel: number;
  shipmentsNeedingReplacement: number;
};

export type PackingItem = {
  productId: number;
  productVariantId: number;
  sku: string;
  productName: string;
  imageUrl: string | null;
  optionValues: { optionValueName: string }[];
  allocatedQuantity: number;
  packedQuantity: number;
  remainingQuantity: number;
  shippingPreference: string;
  customerNote: string | null;
  addOns: {
    name: string;
    choiceLabel: string | null;
    text: string | null;
    chargeQuantity: number;
    isPersonalised: boolean;
  }[];
};

export type RemainingItem = {
  id: number;
  orderItemId: number;
  productVariantId: number;
  quantity: number;
  type: number;
};

export type PackingDetail = {
  orderWarehouseId: number;
  orderId: number;
  warehouseId: number;
  warehouseName: string;
  totalQuantity: number;
  status: number;
  note: string | null;
  customerNote: string | null;
  packedItems: PackingItem[];
  remainingItems: RemainingItem[];
  shipments: { id: number; status: number; shippingMethod: string | null; parcelCount: number; itemQuantity: number }[];
};

export type ParcelSpec = {
  totalWeight: number;
  height: number;
  width: number;
  length: number;
  declaredValue: number | null;
};

export type Parcel = {
  parcelId: number;
  parcelNumber: number;
  calculatedSpec: ParcelSpec;
  finalSpec: ParcelSpec;
  isManuallyAdjusted: boolean;
  isOversized: boolean;
  totalItemQuantity: number;
  scanComplete: boolean;
  // Tiền hãng thu hộ ở kiện (chốt lúc mua nhãn, in trên nhãn); null = không thu hộ / chưa có nhãn
  codAmount: number | null;
  warnings: { code: string; message: string; severity: string }[];
  items: {
    orderItemId: number;
    productVariantId: number;
    quantity: number;
    scannedQuantity: number;
    barcode: string | null;
    sku: string | null;
    productName: string | null;
  }[];
};

export type Shipment = {
  shipmentId: number;
  shipmentNumber: number;
  status: number; // OrderWarehouseShipmentStatus
  packingStatus: 0 | 1;
  labelPurchaseStatus: number; // LabelPurchaseStatus
  checkoutShippingMethod: string;
  checkoutShippingRate: number;
  checkoutCurrency: string;
  fulfillmentShippingMethod: string | null;
  shippingProvider: string | null;
  trackingNumber: string | null;
  labelUrl: string | null;
  labelPurchasedAt: string | null;
  parcelCount: number;
  totalItemQuantity: number;
  // Shop bật Packing.RequireScanBeforeConfirm: phải quét đủ mới xác nhận đóng gói
  scanRequired: boolean;
  parcels: Parcel[];
};

export type Rate = {
  rateId: string;
  providerCode: string | null;
  method: number;
  service: string;
  carrier: string;
  rate: number;
  currency: string;
  deliveryDays: number | null;
  deliveryDateGuaranteed: boolean;
};

export type ShipmentManagement = {
  shipmentId: number;
  trackingNumber: string | null;
  labelUrl: string | null;
  availableRates: { rates: Rate[]; addressRejected: boolean } | null;
  checkoutRate: { carrier: string | null; service: string | null; rate: number; currency: string | null } | null;
  purchasedRate: { carrier: string; service: string; rate: number; currency: string } | null;
};

const QUEUE_KEY = ["warehouse-queue"] as const;
const packingKey = (orderId: number, warehouseId: number) => ["packing", orderId, warehouseId] as const;

export function useWarehouseQueue(query: {
  warehouseId?: number;
  statuses: number[];
  search?: string;
  page: number;
  newestFirst?: boolean;
}) {
  return useQuery({
    queryKey: [...QUEUE_KEY, query],
    queryFn: async () =>
      (
        await api.GET("/api/warehouse/orders", {
          params: {
            query: {
              WarehouseId: query.warehouseId,
              Statuses: query.statuses.length ? (query.statuses as Schemas["OrderWarehouseStatus"][]) : undefined,
              Search: query.search || undefined,
              CurrentPage: query.page,
              PageSize: 20,
              Descending: query.newestFirst || undefined,
            },
          },
        })
      ).data as unknown as PagedResult<QueueItem>,
    placeholderData: keepPreviousData,
  });
}

export function usePackingDetail(orderId: number, warehouseId: number) {
  return useQuery({
    queryKey: [...packingKey(orderId, warehouseId), "detail"],
    queryFn: async () =>
      (
        await api.GET("/api/warehouse/orders/{orderId}/warehouses/{warehouseId}/packing", {
          params: { path: { orderId, warehouseId } },
        })
      ).data as unknown as PackingDetail,
  });
}

export function useShipment(orderId: number, warehouseId: number, shipmentId: number) {
  return useQuery({
    queryKey: [...packingKey(orderId, warehouseId), "shipment", shipmentId],
    queryFn: async () =>
      (
        await api.GET("/api/warehouse/orders/{orderId}/warehouses/{warehouseId}/packing/shipments/{shipmentId}", {
          params: { path: { orderId, warehouseId, shipmentId } },
        })
      ).data as unknown as Shipment,
  });
}

// Hành trình hãng của một kiện giao (mới nhất trước). Chưa có realtime: hỏi lại mỗi 60 s tới khi kiện tới trạng thái cuối.
export function useShipmentTracking(orderId: number, warehouseId: number, shipmentId: number, enabled: boolean) {
  // Kênh realtime sống: mốc hãng mới tới qua gợi ý "shipment"; hỏi lại thưa chỉ để dự phòng
  const live = useRealtimeLive();
  return useQuery({
    queryKey: [...packingKey(orderId, warehouseId), "tracking", shipmentId],
    enabled,
    refetchInterval: (query) =>
      enabled && trackingIsLive(query.state.data) ? pollInterval(live, TRACKING_REFRESH_MS) : false,
    queryFn: async () =>
      ((
        await api.GET(
          "/api/warehouse/orders/{orderId}/warehouses/{warehouseId}/packing/shipments/{shipmentId}/tracking",
          { params: { path: { orderId, warehouseId, shipmentId } } },
        )
      ).data ?? []) as unknown as TrackingEvent[],
  });
}

// Làm mới trạng thái đơn tại kho + một kiện giao (vd. hành trình hãng vừa có mốc mới do webhook đổi trạng thái)
export function useRefreshPackingStatus(orderId: number, warehouseId: number, shipmentId: number) {
  const queryClient = useQueryClient();
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: [...packingKey(orderId, warehouseId), "detail"] }),
      queryClient.invalidateQueries({ queryKey: [...packingKey(orderId, warehouseId), "shipment", shipmentId] }),
      queryClient.invalidateQueries({ queryKey: QUEUE_KEY }),
    ]);
}

export type PackingAction =
  | { kind: "createShipment" }
  | {
      kind: "createParcel";
      shipmentId: number;
      items: { orderItemId: number; productVariantId: number; quantity: number }[];
    }
  | { kind: "deleteParcel"; shipmentId: number; parcelId: number }
  // Tách / gộp (parcel-split-rules.ts dựng body): chuyển một phần hàng sang kiện mới, gộp kiện, tách kiện sang lô giao riêng
  | {
      kind: "splitParcel";
      shipmentId: number;
      parcelId: number;
      items: { productVariantId: number; quantity: number }[];
    }
  | { kind: "mergeParcels"; shipmentId: number; parcelIds: number[] }
  | {
      kind: "splitShipment";
      shipmentId: number;
      parcels: { parcelId: number; items: { productVariantId: number; quantity: number }[] }[];
    }
  | { kind: "deleteShipment"; shipmentId: number }
  | { kind: "scan"; shipmentId: number; parcelId: number; code: string; quantity: number }
  | { kind: "resetScans"; shipmentId: number; parcelId: number }
  | {
      kind: "spec";
      shipmentId: number;
      parcelId: number;
      weight: number;
      length: number;
      width: number;
      height: number;
    }
  // Dùng quy cách mặc định: bỏ kích thước nhập tay, backend tính lại từ quy cách đóng gói của hàng trong kiện
  | { kind: "resetSpec"; shipmentId: number; parcelId: number }
  | { kind: "confirm"; shipmentId: number }
  | { kind: "rates"; shipmentId: number }
  | { kind: "selectRate"; shipmentId: number; rateId: string }
  // Mua nhãn = tạo vận đơn thật ở hãng (tốn phí); đối soát = hỏi lại hãng khi lần mua trước chưa rõ kết quả
  | { kind: "buyLabel"; shipmentId: number; rateId: string }
  | { kind: "reconcile"; shipmentId: number }
  // Hủy nhãn khi hãng chưa lấy hàng (đặt nhầm, hãng không có tài xế, đổi hãng): kiện về "đã đóng gói" để mua lại
  | { kind: "voidLabel"; shipmentId: number };

export function usePackingAction(orderId: number, warehouseId: number) {
  const queryClient = useQueryClient();
  const base = { orderId, warehouseId };
  return useMutation({
    mutationFn: async (action: PackingAction): Promise<ShipmentManagement | void> => {
      const prefix = "/api/warehouse/orders/{orderId}/warehouses/{warehouseId}/packing/shipments" as const;
      switch (action.kind) {
        case "createShipment":
          await api.POST(prefix, { params: { path: base } });
          return;
        case "createParcel":
          await api.POST(`${prefix}/{shipmentId}/parcels`, {
            params: { path: { ...base, shipmentId: action.shipmentId } },
            body: { orderWarehouseShipmentId: action.shipmentId, createParcelItems: action.items },
          });
          return;
        case "deleteParcel":
          await api.DELETE(`${prefix}/{shipmentId}/parcels/{parcelId}`, {
            params: { path: { ...base, shipmentId: action.shipmentId, parcelId: action.parcelId } },
          });
          return;
        case "splitParcel":
          await api.POST(`${prefix}/{shipmentId}/parcels/{parcelId}/split`, {
            params: { path: { ...base, shipmentId: action.shipmentId, parcelId: action.parcelId } },
            body: { parcelItems: action.items },
          });
          return;
        case "mergeParcels":
          await api.POST(`${prefix}/{shipmentId}/parcels/merge`, {
            params: { path: { ...base, shipmentId: action.shipmentId } },
            body: { parcelIds: action.parcelIds },
          });
          return;
        case "splitShipment":
          await api.POST(`${prefix}/{shipmentId}/split`, {
            params: { path: { ...base, shipmentId: action.shipmentId } },
            body: { parcels: action.parcels },
          });
          return;
        case "deleteShipment":
          await api.DELETE(`${prefix}/{shipmentId}`, {
            params: { path: { ...base, shipmentId: action.shipmentId } },
          });
          return;
        case "scan":
          await api.POST(`${prefix}/{shipmentId}/parcels/{parcelId}/scan`, {
            params: { path: { ...base, shipmentId: action.shipmentId, parcelId: action.parcelId } },
            body: { code: action.code, quantity: action.quantity },
          });
          return;
        case "resetScans":
          await api.DELETE(`${prefix}/{shipmentId}/parcels/{parcelId}/scan`, {
            params: { path: { ...base, shipmentId: action.shipmentId, parcelId: action.parcelId } },
          });
          return;
        case "spec":
          await api.PUT(`${prefix}/{shipmentId}/parcels/{parcelId}/spec`, {
            params: { path: { ...base, shipmentId: action.shipmentId, parcelId: action.parcelId } },
            body: {
              actualWeight: action.weight,
              actualLength: action.length,
              actualWidth: action.width,
              actualHeight: action.height,
            },
          });
          return;
        case "resetSpec":
          await api.DELETE(`${prefix}/{shipmentId}/parcels/{parcelId}/spec`, {
            params: { path: { ...base, shipmentId: action.shipmentId, parcelId: action.parcelId } },
          });
          return;
        case "confirm":
          await api.POST(`${prefix}/{shipmentId}/confirm-packing`, {
            params: { path: { ...base, shipmentId: action.shipmentId } },
          });
          return;
        case "rates":
          return (
            await api.POST(`${prefix}/{shipmentId}/rates`, {
              params: { path: { ...base, shipmentId: action.shipmentId } },
            })
          ).data as unknown as ShipmentManagement;
        case "selectRate":
          return (
            await api.PUT(`${prefix}/{shipmentId}/select-rate`, {
              params: { path: { ...base, shipmentId: action.shipmentId } },
              body: { rateId: action.rateId },
            })
          ).data as unknown as ShipmentManagement;
        case "buyLabel":
          return (
            await api.POST(`${prefix}/{shipmentId}/buy-label`, {
              params: { path: { ...base, shipmentId: action.shipmentId } },
              body: { rateId: action.rateId },
            })
          ).data as unknown as ShipmentManagement;
        case "reconcile":
          return (
            await api.POST(`${prefix}/{shipmentId}/reconcile-label`, {
              params: { path: { ...base, shipmentId: action.shipmentId } },
            })
          ).data as unknown as ShipmentManagement;
        case "voidLabel":
          return (
            await api.POST(`${prefix}/{shipmentId}/void-label`, {
              params: { path: { ...base, shipmentId: action.shipmentId } },
            })
          ).data as unknown as ShipmentManagement;
      }
    },
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: packingKey(orderId, warehouseId) }),
        queryClient.invalidateQueries({ queryKey: QUEUE_KEY }),
      ]),
  });
}
