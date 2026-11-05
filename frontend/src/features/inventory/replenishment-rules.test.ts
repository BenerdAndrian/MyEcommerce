import { describe, expect, it } from "vitest";
import {
  ReplenishmentStatus,
  canEditReorderPoint,
  remainingLines,
  reorderPointBlocker,
  replenishmentActions,
  requestBlocker,
  suggestionDraft,
  type ReorderPoint,
  type Replenishment,
  type ReplenishmentLine,
} from "./replenishment-rules";

const line = (patch: Partial<ReplenishmentLine> = {}): ReplenishmentLine => ({
  productVariantId: 6,
  sku: "DEV-CASE-01",
  productName: "Ốp lưng",
  quantity: 10,
  receivedQuantity: 0,
  incomingQuantity: 0,
  currentAvailable: 1,
  ...patch,
});

const request = (status: number): Replenishment => ({
  requestId: 1,
  warehouseId: 1,
  warehouseName: "Kho HCM",
  status,
  reason: 1,
  fulfillment: 0,
  note: null,
  requestedByUserId: 7,
  requestedAt: "2026-11-05T00:00:00Z",
  decidedAt: null,
  decisionNote: null,
  lines: [line()],
  purchaseOrderIds: [],
  transferIds: [],
});

const admin = { userId: 1, isAdmin: true };
const requester = { userId: 7, isAdmin: false };
const otherStaff = { userId: 8, isAdmin: false };

describe("yêu cầu bổ sung hàng", () => {
  it("Admin duyệt / từ chối yêu cầu chờ duyệt; người gửi hoặc Admin hủy; đã duyệt thì Admin đáp ứng / đóng", () => {
    expect(replenishmentActions(request(ReplenishmentStatus.Submitted), admin)).toMatchObject({
      canApprove: true,
      canReject: true,
      canCancel: true,
      canFulfil: false,
    });
    expect(replenishmentActions(request(ReplenishmentStatus.Submitted), requester)).toMatchObject({
      canApprove: false,
      canCancel: true,
    });
    expect(replenishmentActions(request(ReplenishmentStatus.Submitted), otherStaff).canCancel).toBe(false);
    expect(replenishmentActions(request(ReplenishmentStatus.Approved), admin)).toMatchObject({
      canFulfil: true,
      canClose: true,
      canCancel: false,
    });
    expect(replenishmentActions(request(ReplenishmentStatus.Approved), requester).canFulfil).toBe(false);
  });

  it("phần còn thiếu = xin − đã nhận − đang về, bỏ dòng đủ", () => {
    expect(
      remainingLines([
        line({ quantity: 10, receivedQuantity: 3, incomingQuantity: 2 }),
        line({ productVariantId: 7, quantity: 4, receivedQuantity: 4 }),
        line({ productVariantId: 8, quantity: 2, incomingQuantity: 5 }),
      ]),
    ).toEqual([{ productVariantId: 6, quantity: 5 }]);
  });

  it("yêu cầu mới: kho, dòng, số > 0, không trùng, lý do khác phải ghi chú", () => {
    const ok = { warehouseId: 1, reason: 1, note: "", lines: [{ productVariantId: 6, quantity: 2 }] };
    expect(requestBlocker(ok)).toBeNull();
    expect(requestBlocker({ ...ok, warehouseId: null })).toContain("kho");
    expect(requestBlocker({ ...ok, lines: [] })).toContain("ít nhất");
    expect(requestBlocker({ ...ok, lines: [{ productVariantId: 6, quantity: 0 }] })).toContain("lớn hơn 0");
    expect(requestBlocker({ ...ok, lines: [...ok.lines, ...ok.lines] })).toContain("trùng");
    expect(requestBlocker({ ...ok, reason: 3 })).toContain("lý do khác");
    expect(requestBlocker({ ...ok, reason: 3, note: "Mùa cao điểm" })).toBeNull();
  });

  it("gợi ý → dòng nháp có tên + SKU", () => {
    expect(
      suggestionDraft([
        {
          warehouseId: 1,
          productVariantId: 6,
          suggestedQuantity: 8,
          reason: 1,
          detail: "Còn 1",
          sku: "S",
          productName: "P",
        },
      ]),
    ).toEqual([{ productVariantId: 6, label: "P · S", quantity: 8, detail: "Còn 1" }]);
  });
});

describe("ngưỡng tồn", () => {
  const point = (warehouseId: number | null): ReorderPoint => ({
    reorderPointId: 1,
    warehouseId,
    productVariantId: 6,
    productId: null,
    minQuantity: 5,
    updatedAt: "2026-11-05T00:00:00Z",
    warehouseName: null,
    productName: "Ốp lưng",
    sku: "DEV-CASE-01",
  });

  it("0 … 1 000 000; mọi kho chỉ Admin", () => {
    expect(reorderPointBlocker({ minQuantity: 0, allWarehouses: false, isAdmin: false })).toBeNull();
    expect(reorderPointBlocker({ minQuantity: -1, allWarehouses: false, isAdmin: true })).toContain("từ 0");
    expect(reorderPointBlocker({ minQuantity: 1_000_001, allWarehouses: false, isAdmin: true })).toContain("từ 0");
    expect(reorderPointBlocker({ minQuantity: 5, allWarehouses: true, isAdmin: false })).toContain("quản trị viên");
  });

  it("nhân viên sửa ngưỡng riêng kho mình; ngưỡng mọi kho chỉ Admin", () => {
    const staff = { isAdmin: false, warehouseIds: [1] };
    expect(canEditReorderPoint(point(1), staff)).toBe(true);
    expect(canEditReorderPoint(point(2), staff)).toBe(false);
    expect(canEditReorderPoint(point(null), staff)).toBe(false);
    expect(canEditReorderPoint(point(null), { isAdmin: true, warehouseIds: [] })).toBe(true);
  });
});
