import type { StatusMap } from "@/components/common/data-display";

// Điều chuyển hàng giữa các kho (api/inventory/transfers). Admin duyệt (giữ hàng ở kho đi), kho đi xuất (trừ tồn, hàng "đang
// chuyển"), kho đến nhận theo số thực tế; thiếu → Chênh lệch, Admin ghi mất / hỏng. Hàm thuần (có test), cùng luật backend.

export const TransferStatus = {
  Requested: 0,
  Approved: 1,
  Shipped: 2,
  Completed: 3,
  Discrepancy: 4,
  Rejected: 5,
  Cancelled: 6,
} as const;

export const TRANSFER_STATUS: StatusMap<number> = {
  0: { label: "Chờ duyệt", tone: "warning" },
  1: { label: "Đã duyệt, chờ xuất", tone: "info" },
  2: { label: "Đang chuyển", tone: "info" },
  3: { label: "Hoàn tất", tone: "success" },
  4: { label: "Chênh lệch", tone: "danger" },
  5: { label: "Từ chối", tone: "neutral" },
  6: { label: "Đã hủy", tone: "neutral" },
};

export const TRANSFER_ACTION: Record<number, string> = {
  0: "Đề xuất",
  1: "Duyệt",
  2: "Từ chối",
  3: "Hủy",
  4: "Xuất kho",
  5: "Nhận hàng",
  6: "Xử lý chênh lệch",
  7: "Hoàn tất",
  8: "Mua vận đơn",
  9: "Hủy vận đơn",
  10: "Hãng đã lấy hàng",
  11: "Hãng đã giao",
  12: "Hãng báo sự cố",
};

export type TransferLine = {
  productVariantId: number;
  sku: string;
  productName: string;
  quantity: number;
  shippedQuantity: number;
  receivedQuantity: number;
  lostQuantity: number;
  inTransitQuantity: number;
  note: string | null;
};

export type StockTransfer = {
  transferId: number;
  code: string;
  fromWarehouseId: number;
  fromWarehouseName: string;
  toWarehouseId: number;
  toWarehouseName: string;
  status: number;
  reason: string | null;
  requestedAt: string;
  approvedAt: string | null;
  shippedAt: string | null;
  shippingNote: string | null;
  shippingMode: number | null;
  completedAt: string | null;
  closeReason: string | null;
  lines: TransferLine[];
  events: { action: number; userId: number; userName: string; at: string; note: string | null }[];
};

export type TransferViewer = { userId: number; isAdmin: boolean; operableWarehouseIds: number[] };

const canOperate = (me: TransferViewer, warehouseId: number) =>
  me.isAdmin || me.operableWarehouseIds.includes(warehouseId);

export function transferActions(t: StockTransfer, me: TransferViewer) {
  const requestedBy = t.events.find((e) => e.action === 0)?.userId;
  return {
    canApprove: me.isAdmin && t.status === TransferStatus.Requested,
    canReject: me.isAdmin && t.status === TransferStatus.Requested,
    // Người đề xuất hủy phiếu chưa duyệt; phiếu đã duyệt chỉ Admin hủy (nhả giữ hàng)
    canCancel:
      (t.status === TransferStatus.Requested && (me.isAdmin || requestedBy === me.userId)) ||
      (t.status === TransferStatus.Approved && me.isAdmin),
    canShip: t.status === TransferStatus.Approved && canOperate(me, t.fromWarehouseId),
    canReceive:
      (t.status === TransferStatus.Shipped || t.status === TransferStatus.Discrepancy) &&
      canOperate(me, t.toWarehouseId) &&
      t.lines.some((l) => l.inTransitQuantity > 0),
    canResolve:
      me.isAdmin &&
      (t.status === TransferStatus.Shipped || t.status === TransferStatus.Discrepancy) &&
      t.lines.some((l) => l.inTransitQuantity > 0),
  };
}

// Dòng xuất / nhận / mất: chỉ gửi số trong khoảng cho phép, bỏ dòng 0 (xuất / nhận) — lỗi tiếng Việt nếu không có dòng nào
export function quantityLines(
  lines: TransferLine[],
  input: Record<number, number>,
  max: (line: TransferLine) => number,
  emptyMessage: string,
): { productVariantId: number; quantity: number }[] | { error: string } {
  const result = lines
    .map((line) => ({
      productVariantId: line.productVariantId,
      quantity: Math.min(max(line), Math.max(0, Math.floor(input[line.productVariantId] ?? 0))),
    }))
    .filter((line) => line.quantity > 0);
  return result.length === 0 ? { error: emptyMessage } : result;
}

// Phiếu mới: kho đi ≠ kho đến, có dòng, số lượng > 0, không trùng sản phẩm
export function createBlocker(form: {
  fromWarehouseId: number | null;
  toWarehouseId: number | null;
  lines: { productVariantId: number; quantity: number }[];
}): string | null {
  if (!form.fromWarehouseId || !form.toWarehouseId) return "Chọn kho đi và kho đến.";
  if (form.fromWarehouseId === form.toWarehouseId) return "Kho đi và kho đến phải khác nhau.";
  if (form.lines.length === 0) return "Thêm ít nhất một sản phẩm.";
  if (form.lines.some((l) => !Number.isInteger(l.quantity) || l.quantity <= 0))
    return "Số lượng mỗi dòng phải lớn hơn 0.";
  if (new Set(form.lines.map((l) => l.productVariantId)).size !== form.lines.length) return "Sản phẩm bị trùng dòng.";
  return null;
}
