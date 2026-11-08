import type { StatusMap } from "@/components/common/data-display";

// Trạng thái kho / kiện giao / nhãn của backend (số) + nhãn hiển thị, một chỗ cho mọi màn kho

// OrderWarehouseStatus
export const WAREHOUSE_ORDER_STATUS: StatusMap<number> = {
  0: { label: "Chờ đóng gói", tone: "warning" },
  1: { label: "Đang đóng gói", tone: "warning" },
  2: { label: "Đã đóng gói", tone: "info" },
  3: { label: "Đã mua nhãn", tone: "info" },
  4: { label: "Hãng đã lấy", tone: "info" },
  5: { label: "Đang vận chuyển", tone: "info" },
  6: { label: "Đang giao", tone: "info" },
  7: { label: "Giao một phần", tone: "info" },
  8: { label: "Đã giao", tone: "success" },
  9: { label: "Hủy một phần", tone: "neutral" },
  10: { label: "Đã hủy", tone: "neutral" },
  11: { label: "Trả một phần", tone: "neutral" },
  12: { label: "Đã trả", tone: "neutral" },
  13: { label: "Hàng trả về", tone: "neutral" },
  14: { label: "Đổi hàng", tone: "neutral" },
  15: { label: "Giao không thành công", tone: "danger" },
};

// Tab của hàng đợi kho → các OrderWarehouseStatus tương ứng. Tab việc cần làm: cũ nhất trước (FIFO); tab lịch sử
// (đã bàn giao cho hãng, đã giao / đóng): mới nhất trước để tra lại đơn vừa gửi.
export const QUEUE_TABS = [
  { key: "todo", label: "Cần đóng gói", statuses: [0, 1], newestFirst: false },
  { key: "packed", label: "Chờ mua nhãn", statuses: [2], newestFirst: false },
  { key: "labelled", label: "Chờ hãng lấy", statuses: [3], newestFirst: false },
  { key: "failed", label: "Giao không thành công", statuses: [15], newestFirst: false },
  // Không gửi trạng thái = mặc định của backend: việc đang mở (đóng gói, chờ nhãn, cần nhãn mới)
  { key: "open", label: "Mọi việc đang mở", statuses: [] as number[], newestFirst: false },
  { key: "shipping", label: "Đang giao", statuses: [4, 5, 6, 7], newestFirst: true },
  { key: "closed", label: "Đã giao / đóng", statuses: [8, 9, 10, 11, 12, 13, 14], newestFirst: true },
] as const;
export type QueueTabKey = (typeof QUEUE_TABS)[number]["key"];

// Tìm theo mã đơn: tìm mọi trạng thái (đơn đã giao / đã trả cũng ra), không chỉ trong tab đang mở
export const ALL_WAREHOUSE_STATUSES = Object.keys(WAREHOUSE_ORDER_STATUS).map(Number);

export function queueQuery(tab: QueueTabKey, search: string | undefined) {
  const current = QUEUE_TABS.find((item) => item.key === tab) ?? QUEUE_TABS[0];
  return search
    ? { statuses: ALL_WAREHOUSE_STATUSES, newestFirst: true }
    : { statuses: [...current.statuses], newestFirst: current.newestFirst };
}

// OrderWarehouseShipmentStatus
export const SHIPMENT_STATUS: StatusMap<number> = {
  0: { label: "Đang đóng gói", tone: "warning" },
  1: { label: "Đã đóng gói", tone: "info" },
  2: { label: "Đã mua nhãn", tone: "info" },
  3: { label: "Hãng đã lấy", tone: "info" },
  4: { label: "Đang vận chuyển", tone: "info" },
  5: { label: "Đang giao", tone: "info" },
  6: { label: "Giao một phần", tone: "info" },
  7: { label: "Đã giao", tone: "success" },
  8: { label: "Lỗi một phần", tone: "danger" },
  9: { label: "Giao không thành công", tone: "danger" },
  10: { label: "Hủy một phần", tone: "neutral" },
  11: { label: "Đã hủy", tone: "neutral" },
  12: { label: "Trả một phần", tone: "neutral" },
  13: { label: "Đã trả", tone: "neutral" },
};

// LabelPurchaseStatus (0 = Purchased)
export const LabelStatus = {
  Purchased: 0,
  NotPurchased: 1,
  Voided: 2,
  NeedsReplacement: 3,
  Failed: 4,
  InProgress: 5,
} as const;

export const LABEL_STATUS: StatusMap<number> = {
  0: { label: "Đã có nhãn", tone: "success" },
  1: { label: "Chưa mua nhãn", tone: "neutral" },
  2: { label: "Nhãn đã hủy", tone: "neutral" },
  3: { label: "Cần mua nhãn mới", tone: "warning" },
  4: { label: "Mua nhãn lỗi", tone: "danger" },
  5: { label: "Đang mua nhãn", tone: "warning" },
};

// Kiện giao còn sửa được (thêm / xóa kiện hàng, quét, sửa kích thước) khi đang đóng gói và chưa giữ nhãn ở hãng
export function shipmentEditable(shipment: { packingStatus: number; labelPurchaseStatus: number }): boolean {
  return (
    shipment.packingStatus === 0 &&
    shipment.labelPurchaseStatus !== LabelStatus.Purchased &&
    shipment.labelPurchaseStatus !== LabelStatus.InProgress
  );
}

// Hủy nhãn (đơn hàng, màn đóng gói): khi nhãn đã mua; backend chặn nếu hãng đã lấy hàng hoặc hãng từ chối hủy
export function canVoidLabel(shipment: { labelPurchaseStatus: number }): boolean {
  return shipment.labelPurchaseStatus === LabelStatus.Purchased;
}

// Mua nhãn được khi đã xác nhận đóng gói và chưa có nhãn (hoặc nhãn cũ đã hủy / lỗi / cần thay)
export function canBuyLabel(shipment: { packingStatus: number; labelPurchaseStatus: number }): boolean {
  return (
    shipment.packingStatus === 1 &&
    shipment.labelPurchaseStatus !== LabelStatus.Purchased &&
    shipment.labelPurchaseStatus !== LabelStatus.InProgress
  );
}

// Giá lấy được từ hãng: backend gắn cùng một giá của hãng vào nhiều cách giao (vd. "Tiết kiệm" = rẻ nhất và "Nhanh" =
// nhanh nhất cùng trỏ một giá GHN khi hãng chỉ có một dịch vụ) → cùng rateId. Màn mua nhãn chọn theo rateId nên chỉ
// hiện một dòng mỗi rateId (giữ thứ tự backend trả).
export function uniqueRates<T extends { rateId: string }>(rates: readonly T[]): T[] {
  const seen = new Set<string>();
  return rates.filter((rate) => (seen.has(rate.rateId) ? false : (seen.add(rate.rateId), true)));
}

// Quét mã khi đóng gói là tùy chọn trừ khi shop bật Packing.RequireScanBeforeConfirm. Kiện không quét vẫn có đủ hàng:
// chỉ hiện tiến độ quét khi đã bắt đầu quét hoặc shop bắt buộc quét (không hiện "0/10" như thể kiện rỗng).
export function itemScanLabel(
  item: { quantity: number; scannedQuantity: number },
  scanRequired: boolean,
): { text: string; done: boolean } | null {
  if (item.scannedQuantity <= 0 && !scanRequired) return null;
  const done = item.scannedQuantity >= item.quantity;
  return { text: `đã quét ${item.scannedQuantity}/${item.quantity}`, done };
}

export function parcelScanBadge(
  parcel: { scanComplete: boolean; items: { quantity: number; scannedQuantity: number }[] },
  scanRequired: boolean,
): { label: string; tone: "success" | "warning" | "neutral" } | null {
  if (parcel.scanComplete) return { label: "Đã quét đủ", tone: "success" };
  if (parcel.items.some((item) => item.scannedQuantity > 0)) return { label: "Đang quét", tone: "warning" };
  return scanRequired ? { label: "Chưa quét", tone: "warning" } : null;
}
