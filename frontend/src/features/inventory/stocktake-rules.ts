import type { StatusMap } from "@/components/common/data-display";

// Kiểm kê theo kho (api/inventory/stocktakes): lập phiếu → đếm MÙ (không thấy số sổ) → nộp → duyệt (chênh lệch vượt ngưỡng: chỉ Admin)
// → ghi thiếu / thừa vào sổ kho theo giá vốn bình quân. Phiếu đã duyệt không sửa. Hàm thuần (có test).

export const StocktakeStatus = { Counting: 0, Submitted: 1, Approved: 2, Rejected: 3, Cancelled: 4 } as const;

export const STOCKTAKE_STATUS: StatusMap<number> = {
  0: { label: "Đang đếm", tone: "warning" },
  1: { label: "Chờ duyệt", tone: "info" },
  2: { label: "Đã duyệt", tone: "success" },
  3: { label: "Không duyệt", tone: "danger" },
  4: { label: "Đã hủy", tone: "neutral" },
};

export type StocktakeLot = {
  stockLotId: number | null;
  expiresAt: string | null;
  countedQuantity: number;
  bookQuantity: number | null;
  variance: number | null;
};

export type StocktakeLine = {
  productVariantId: number;
  sku: string;
  productName: string;
  tracksExpiry: boolean;
  countedQuantity: number | null;
  countedAt: string | null;
  expiresAt: string | null;
  bookQuantity: number | null;
  variance: number | null;
  unitCost: number | null;
  varianceValue: number | null;
  postedDelta: number | null;
  supersededByStocktakeId: number | null;
  lots: StocktakeLot[];
  countableLots: { stockLotId: number; expiresAt: string | null }[];
};

export type Stocktake = {
  stocktakeId: number;
  code: string;
  warehouseId: number;
  status: number;
  shiftId: number | null;
  note: string | null;
  createdByUserId: number;
  createdAt: string;
  submittedByUserId: number | null;
  submittedAt: string | null;
  varianceValue: number | null;
  approvalThreshold: number | null;
  requiresAdmin: boolean;
  reviewedByUserId: number | null;
  reviewedAt: string | null;
  reviewNote: string | null;
  lossValue: number;
  gainValue: number;
  totalLines: number;
  countedLines: number;
  lines: StocktakeLine[];
};

export type VarianceRow = {
  productVariantId: number;
  sku: string;
  productName: string;
  lossQuantity: number;
  lossValue: number;
  gainQuantity: number;
  gainValue: number;
  writeOffQuantity: number;
  writeOffValue: number;
  netLossValue: number;
};

export function stocktakeActions(sheet: Stocktake, me: { isAdmin: boolean; canOperate: boolean }) {
  const counting = sheet.status === StocktakeStatus.Counting;
  const review = sheet.status === StocktakeStatus.Submitted && (me.isAdmin || (me.canOperate && !sheet.requiresAdmin));
  return {
    canCount: counting && (me.isAdmin || me.canOperate),
    canSubmit: counting && (me.isAdmin || me.canOperate) && sheet.countedLines > 0,
    canCancel: counting && (me.isAdmin || me.canOperate),
    canReview: review,
    // Vượt ngưỡng mà người xem không phải Admin → hiện lý do thay cho nút duyệt
    needsAdmin: sheet.status === StocktakeStatus.Submitted && sheet.requiresAdmin && !me.isAdmin,
  };
}

// Số đếm nhập trên màn (chuỗi) → dòng gửi PUT counts; chỉ gửi dòng đã nhập; số phải là nguyên ≥ 0
export function countLines(
  input: Record<number, string>,
): { productVariantId: number; countedQuantity: number }[] | { error: string } {
  const lines: { productVariantId: number; countedQuantity: number }[] = [];
  for (const [id, raw] of Object.entries(input)) {
    if (raw.trim() === "") continue;
    const value = Number(raw);
    if (!Number.isInteger(value) || value < 0) return { error: "Số đếm phải là số nguyên từ 0 trở lên." };
    lines.push({ productVariantId: Number(id), countedQuantity: value });
  }
  return lines.length === 0 ? { error: "Nhập số đếm cho ít nhất một hàng." } : lines;
}

// Hàng theo hạn bị thừa mà người đếm chưa ghi hạn → người duyệt phải nhập hạn trước khi duyệt
export function surplusNeedingExpiry(sheet: Stocktake): StocktakeLine[] {
  return sheet.lines.filter((l) => l.tracksExpiry && (l.variance ?? 0) > 0 && !l.expiresAt && l.lots.length === 0);
}
