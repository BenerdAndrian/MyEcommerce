import type { StatusMap } from "@/components/common/data-display";
import { TransferStatus, type StockTransfer } from "./transfer-rules";

// Vận đơn qua hãng cho phiếu điều chuyển (api/inventory/transfers/{id}/shipping): kho đi lấy giá → mua label → in nhãn;
// hãng lấy hàng → phiếu tự ghi "đã xuất"; hãng giao → kho đến kiểm + nhận. Không mua label = vận chuyển nội bộ.
// Hàm thuần (có test), cùng luật backend TransferShippingRules / TransferShippingService.

export const TransferLabelStatus = {
  NotQuoted: 0,
  Quoted: 1,
  PurchaseInProgress: 2,
  Purchased: 3,
  Failed: 4,
  Voided: 5,
} as const;

export const TRANSFER_LABEL_STATUS: StatusMap<number> = {
  0: { label: "Chưa lấy giá", tone: "neutral" },
  1: { label: "Đã có báo giá", tone: "info" },
  2: { label: "Đang mua / chờ đối soát", tone: "warning" },
  3: { label: "Đã mua vận đơn", tone: "success" },
  4: { label: "Mua thất bại", tone: "danger" },
  5: { label: "Đã hủy vận đơn", tone: "neutral" },
};

export const TRANSFER_PARCEL_STATUS: StatusMap<number> = {
  0: { label: "Chờ mua nhãn", tone: "neutral" },
  1: { label: "Chờ hãng lấy", tone: "info" },
  2: { label: "Đang vận chuyển", tone: "info" },
  3: { label: "Đã giao", tone: "success" },
  4: { label: "Sự cố ở hãng", tone: "danger" },
  5: { label: "Đã hủy", tone: "neutral" },
};

export type TransferRate = {
  rateId: string;
  providerCode: string | null;
  carrier: string;
  service: string;
  rate: number;
  currency: string;
  deliveryDays: number | null;
};

export type TransferParcel = {
  parcelId: number;
  weight: number;
  length: number;
  width: number;
  height: number;
  declaredValue: number;
  status: number;
  trackingCode: string | null;
  trackingUrl: string | null;
  labelUrl: string | null;
};

export type TransferShipping = {
  transferId: number;
  mode: number | null; // TransferShippingMode: 0 nội bộ, 1 qua hãng (ghi khi xuất)
  labelStatus: number;
  providerCode: string | null;
  carrier: string | null;
  service: string | null;
  rate: number | null;
  currency: string | null;
  quotedAt: string | null;
  purchasedAt: string | null;
  pickedUpAt: string | null;
  deliveredAt: string | null;
  lastError: string | null;
  rates: TransferRate[];
  parcels: TransferParcel[];
};

// canOperateFrom: người phụ trách kho đi (cờ backend trên phiếu; Admin không tự vận hành kho) (chỉ kho đi lấy giá / mua / hủy label)
export function transferShippingActions(transfer: StockTransfer, shipping: TransferShipping, canOperateFrom: boolean) {
  const approved = transfer.status === TransferStatus.Approved;
  const holdsLabel =
    shipping.labelStatus === TransferLabelStatus.Purchased ||
    shipping.labelStatus === TransferLabelStatus.PurchaseInProgress;
  return {
    canQuote: canOperateFrom && approved && !holdsLabel,
    canBuy: canOperateFrom && approved && !holdsLabel && shipping.rates.length > 0,
    canReconcile: canOperateFrom && shipping.labelStatus === TransferLabelStatus.PurchaseInProgress,
    // Hủy label: đã mua, phiếu chưa xuất, hãng chưa lấy hàng
    canVoid:
      canOperateFrom &&
      approved &&
      shipping.labelStatus === TransferLabelStatus.Purchased &&
      shipping.pickedUpAt === null,
  };
}

// Panel vận đơn: hiện khi phiếu đang chờ xuất (có thể lấy giá) hoặc đã từng có báo giá / kiện (xem lại tracking)
export function showsShippingPanel(transfer: StockTransfer, shipping: TransferShipping | undefined): boolean {
  if (transfer.status === TransferStatus.Approved) return true;
  return !!shipping && (shipping.labelStatus !== TransferLabelStatus.NotQuoted || shipping.parcels.length > 0);
}

// Đã có label: xuất kho phải đủ số (label khai đủ hàng) — màn xuất kho khóa số
export function shipsByCarrier(shipping: TransferShipping | undefined): boolean {
  return shipping?.labelStatus === TransferLabelStatus.Purchased;
}

// Kiện nhập tay (khi sản phẩm chưa có quy cách đóng gói): gram / cm, số dương, trong giới hạn hợp lý
export const PARCEL_MAX = { weight: 1_000_000, side: 1_000 } as const;

export function parcelBlocker(p: { weight: number; length: number; width: number; height: number }): string | null {
  const ok = (v: number, max: number) => Number.isFinite(v) && v > 0 && v <= max;
  if (!ok(p.weight, PARCEL_MAX.weight)) return "Khối lượng kiện (gram) phải lớn hơn 0.";
  if (![p.length, p.width, p.height].every((v) => ok(v, PARCEL_MAX.side)))
    return "Dài / rộng / cao (cm) phải lớn hơn 0 và không quá 1 000 cm.";
  return null;
}
