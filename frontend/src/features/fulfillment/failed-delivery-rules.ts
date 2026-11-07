// Giao không thành công (api/warehouse/orders/{id}/failed-delivery): kho yêu cầu hãng giao lại / cho hoàn, nhận lại hàng hoàn
// (đếm tốt / hỏng), Admin chốt lỗi của ai → khoản hoàn. Hàm thuần (có test), cùng luật với FailedDeliveryRules của backend.

export const ParcelStatus = {
  Packing: 0,
  PackingConfirmed: 1,
  LabelPurchased: 2,
  InTransit: 3,
  OutForDelivery: 4,
  Delivered: 5,
  DeliveryFailed: 6,
  Returned: 7,
  Cancelled: 8,
} as const;

export const PARCEL_STATUS_LABEL: Record<number, string> = {
  0: "Đang đóng gói",
  1: "Đã đóng gói",
  2: "Đã mua nhãn",
  3: "Đang vận chuyển",
  4: "Đang giao",
  5: "Đã giao",
  6: "Giao không thành công",
  7: "Đang / đã hoàn về",
  8: "Đã hủy",
};

export const FailedAction = { Redeliver: 0, ReturnToSender: 1, ReceivedBack: 2, Resolved: 3 } as const;
export const FAILED_ACTION_LABEL: Record<number, string> = {
  0: "Yêu cầu giao lại",
  1: "Cho hoàn về shop",
  2: "Kho nhận lại hàng hoàn",
  3: "Chốt xử lý tiền",
};
export const Fault = { ShopOrCarrier: 0, Customer: 1 } as const;

export type ReceiptLine = { orderItemId: number; good: number; damaged: number };
export type FailedParcelItem = {
  orderItemId: number;
  good: number;
  damaged: number;
  productName: string | null;
  sku: string | null;
};
export type FailedParcel = { parcelId: number; status: number; trackingCode: string | null; items: FailedParcelItem[] };
export type FailedShipment = {
  shipmentId: number;
  warehouseId: number;
  providerCode: string | null;
  receivedBack: boolean;
  parcels: FailedParcel[];
};
export type FailedDelivery = {
  orderId: number;
  orderStatus: number;
  resolved: boolean;
  shipments: FailedShipment[];
  actions: {
    action: number;
    shipmentId: number | null;
    reason: string | null;
    userId: number;
    userName: string | null;
    at: string;
    detail: string | null;
  }[];
  lastCarrierResults: { trackingCode: string; accepted: boolean; message: string | null }[];
};

const isFailed = (status: number) => status === ParcelStatus.DeliveryFailed || status === ParcelStatus.Returned;

// Lô nào cần xử lý và được làm gì
export function shipmentActions(shipment: FailedShipment) {
  const failed = shipment.parcels.filter((p) => isFailed(p.status));
  return {
    hasFailure: failed.length > 0,
    canRedeliver: shipment.parcels.some((p) => p.status === ParcelStatus.DeliveryFailed),
    canReturn: failed.length > 0 && !shipment.receivedBack,
    canReceive: failed.length > 0 && !shipment.receivedBack,
  };
}

// Admin chốt được khi: chưa chốt, không còn kiện "giao không thành công" (đã nhận lại hoặc đã giao lại), đã nhận lại ít nhất một lô
export function resolveBlocker(data: FailedDelivery): string | null {
  if (data.resolved) return "Đơn đã được chốt xử lý.";
  if (data.shipments.some((s) => s.parcels.some((p) => p.status === ParcelStatus.DeliveryFailed)))
    return "Còn kiện giao không thành công chưa nhận lại hoặc chưa giao lại.";
  if (!data.shipments.some((s) => s.receivedBack)) return "Chưa nhận lại hàng hoàn của đơn này.";
  return null;
}

// Phiếu nhận lại mặc định: mọi món của các kiện thất bại / hoàn = tốt, gộp theo dòng đơn
export function defaultReceipt(
  shipment: FailedShipment,
): (ReceiptLine & { productName: string | null; sku: string | null })[] {
  const lines = new Map<number, ReceiptLine & { productName: string | null; sku: string | null }>();
  for (const parcel of shipment.parcels.filter((p) => isFailed(p.status)))
    for (const item of parcel.items) {
      const current = lines.get(item.orderItemId);
      if (current) current.good += item.good;
      else
        lines.set(item.orderItemId, {
          orderItemId: item.orderItemId,
          good: item.good,
          damaged: 0,
          productName: item.productName,
          sku: item.sku,
        });
    }
  return [...lines.values()];
}

// Đổi số hỏng của một dòng: tốt = tổng đã gửi − hỏng (giữ đúng tổng như backend yêu cầu)
export function setDamaged<T extends ReceiptLine>(lines: T[], orderItemId: number, damaged: number): T[] {
  return lines.map((line) => {
    if (line.orderItemId !== orderItemId) return line;
    const total = line.good + line.damaged;
    const value = Math.min(Math.max(0, Math.floor(damaged) || 0), total);
    return { ...line, damaged: value, good: total - value };
  });
}
