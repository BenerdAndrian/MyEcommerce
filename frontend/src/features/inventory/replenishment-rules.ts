import type { StatusMap } from "@/components/common/data-display";

// Yêu cầu bổ sung hàng (api/inventory/replenishment-requests) + ngưỡng tồn / hàng sắp hết (api/inventory/reorder-points,
// low-stock). Kho xin hàng cho kho mình phụ trách, Admin duyệt rồi đáp ứng bằng điều chuyển (hoặc PO ở màn mua hàng).
// Hàm thuần (có test), cùng luật backend (ReplenishmentRules, ReorderPointRules, ReplenishmentService).

export const ReplenishmentStatus = { Submitted: 0, Approved: 1, Rejected: 2, Cancelled: 3, Closed: 4 } as const;

export const REPLENISHMENT_STATUS: StatusMap<number> = {
  0: { label: "Chờ duyệt", tone: "warning" },
  1: { label: "Đã duyệt, đang đáp ứng", tone: "info" },
  2: { label: "Từ chối", tone: "neutral" },
  3: { label: "Đã hủy", tone: "neutral" },
  4: { label: "Đã đóng", tone: "success" },
};

// Lý do người dùng chọn được (PickupWaiting = 2 do hệ thống gợi ý từ phiếu hẹn nhận hàng đổi ở cửa hàng)
export const REPLENISHMENT_REASONS = [
  { value: 0, label: "Hết hàng" },
  { value: 1, label: "Sắp hết (dưới ngưỡng)" },
  { value: 3, label: "Lý do khác" },
] as const;
export const REPLENISHMENT_REASON_LABEL: Record<number, string> = {
  0: "Hết hàng",
  1: "Sắp hết",
  2: "Chờ hàng cho phiếu hẹn",
  3: "Lý do khác",
};

export const FULFILLMENT: StatusMap<number> = {
  0: { label: "Chưa nhận hàng", tone: "neutral" },
  1: { label: "Nhận một phần", tone: "warning" },
  2: { label: "Đã nhận đủ", tone: "success" },
};

export const NOTE_MAX = 500;

export type ReplenishmentLine = {
  productVariantId: number;
  sku: string;
  productName: string;
  quantity: number;
  receivedQuantity: number;
  incomingQuantity: number;
  currentAvailable: number;
};

export type Replenishment = {
  requestId: number;
  warehouseId: number;
  warehouseName: string;
  status: number;
  reason: number;
  fulfillment: number;
  note: string | null;
  requestedByUserId: number;
  requestedAt: string;
  decidedAt: string | null;
  decisionNote: string | null;
  lines: ReplenishmentLine[];
  purchaseOrderIds: number[];
  transferIds: number[];
};

export type Suggestion = {
  warehouseId: number;
  productVariantId: number;
  suggestedQuantity: number;
  reason: number;
  detail: string;
  sku: string;
  productName: string;
};

export type Viewer = { userId: number; isAdmin: boolean };

export function replenishmentActions(r: Replenishment, me: Viewer) {
  const submitted = r.status === ReplenishmentStatus.Submitted;
  const approved = r.status === ReplenishmentStatus.Approved;
  return {
    canApprove: me.isAdmin && submitted,
    canReject: me.isAdmin && submitted,
    // Người gửi (hoặc Admin) hủy khi chưa duyệt
    canCancel: submitted && (me.isAdmin || r.requestedByUserId === me.userId),
    // Admin đáp ứng bằng điều chuyển / đóng khi đã đủ hoặc không đáp ứng thêm
    canFulfil: me.isAdmin && approved,
    canClose: me.isAdmin && approved,
  };
}

// Phần còn thiếu của từng dòng (chưa nhận, chưa đang về) → số mặc định cho phiếu điều chuyển đáp ứng
export function remainingLines(lines: readonly ReplenishmentLine[]): { productVariantId: number; quantity: number }[] {
  return lines
    .map((l) => ({
      productVariantId: l.productVariantId,
      quantity: Math.max(0, l.quantity - l.receivedQuantity - l.incomingQuantity),
    }))
    .filter((l) => l.quantity > 0);
}

// Yêu cầu mới: có kho, có dòng, số > 0, không trùng sản phẩm, ghi chú khi lý do khác
export function requestBlocker(form: {
  warehouseId: number | null;
  reason: number;
  note: string;
  lines: { productVariantId: number; quantity: number }[];
}): string | null {
  if (!form.warehouseId) return "Chọn kho cần bổ sung.";
  if (form.lines.length === 0) return "Thêm ít nhất một sản phẩm.";
  if (form.lines.some((l) => !Number.isInteger(l.quantity) || l.quantity <= 0))
    return "Số lượng mỗi dòng phải lớn hơn 0.";
  if (new Set(form.lines.map((l) => l.productVariantId)).size !== form.lines.length) return "Sản phẩm bị trùng dòng.";
  if (form.reason === 3 && form.note.trim().length < 3) return "Ghi rõ lý do khác (ít nhất 3 ký tự).";
  return null;
}

// Ngưỡng tồn lấy từ đâu (LowStockItemDto.MinSource)
export const MIN_SOURCE_LABEL: Record<string, string> = {
  WarehouseVariant: "Riêng kho, theo phiên bản",
  Variant: "Mọi kho, theo phiên bản",
  WarehouseProduct: "Riêng kho, theo sản phẩm",
  Product: "Mọi kho, theo sản phẩm",
  Default: "Mặc định hệ thống",
};

export const REORDER_MIN_MAX = 1_000_000;

export type ReorderPoint = {
  reorderPointId: number;
  warehouseId: number | null;
  productVariantId: number | null;
  productId: number | null;
  minQuantity: number;
  updatedAt: string;
  warehouseName: string | null;
  productName: string | null;
  sku: string | null;
};

export type LowStockItem = {
  warehouseId: number;
  warehouseName: string;
  productVariantId: number;
  sku: string;
  productName: string;
  onHand: number;
  reserved: number;
  available: number;
  minQuantity: number;
  minSource: string;
  incomingQuantity: number;
};

// Ngưỡng mới: 0 … 1 000 000 (0 = không cảnh báo mục này); "mọi kho" chỉ Admin
export function reorderPointBlocker(input: {
  minQuantity: number;
  allWarehouses: boolean;
  isAdmin: boolean;
}): string | null {
  if (!Number.isInteger(input.minQuantity) || input.minQuantity < 0 || input.minQuantity > REORDER_MIN_MAX)
    return "Ngưỡng tồn tối thiểu từ 0 tới 1 000 000.";
  if (input.allWarehouses && !input.isAdmin) return "Ngưỡng áp cho mọi kho do quản trị viên đặt.";
  return null;
}

// Nhân viên kho sửa / xóa được ngưỡng riêng của kho mình; ngưỡng mọi kho chỉ Admin
export function canEditReorderPoint(point: ReorderPoint, me: { isAdmin: boolean; warehouseIds: readonly number[] }) {
  return me.isAdmin || (point.warehouseId !== null && me.warehouseIds.includes(point.warehouseId));
}

// Gợi ý của backend (hàng dưới ngưỡng: lên gấp đôi ngưỡng trừ hàng đang về) → dòng nháp của yêu cầu bổ sung
export function suggestionDraft(suggestions: readonly Suggestion[]) {
  return suggestions.map((s) => ({
    productVariantId: s.productVariantId,
    label: s.productName ? `${s.productName} · ${s.sku}` : `Phiên bản #${s.productVariantId}`,
    quantity: s.suggestedQuantity,
    detail: s.detail,
  }));
}
