import { describe, expect, it } from "vitest";
import { StocktakeStatus, countLines, stocktakeActions, surplusNeedingExpiry, type Stocktake } from "./stocktake-rules";

const sheet = (patch: Partial<Stocktake> = {}): Stocktake => ({
  stocktakeId: 1,
  code: "KK000001",
  warehouseId: 1,
  status: StocktakeStatus.Counting,
  shiftId: null,
  note: null,
  createdByUserId: 1,
  createdAt: "2026-11-05T00:00:00Z",
  submittedByUserId: null,
  submittedAt: null,
  varianceValue: null,
  approvalThreshold: null,
  requiresAdmin: false,
  reviewedByUserId: null,
  reviewedAt: null,
  reviewNote: null,
  lossValue: 0,
  gainValue: 0,
  totalLines: 2,
  countedLines: 1,
  lines: [],
  ...patch,
});

const staff = { isAdmin: false, canOperate: true };
const admin = { isAdmin: true, canOperate: false };

describe("kiểm kê", () => {
  it("đang đếm: người thao tác kho đếm / nộp (khi đã đếm ít nhất một hàng) / hủy", () => {
    expect(stocktakeActions(sheet(), staff)).toMatchObject({
      canCount: true,
      canSubmit: true,
      canCancel: true,
      canReview: false,
    });
    expect(stocktakeActions(sheet({ countedLines: 0 }), staff).canSubmit).toBe(false);
    expect(stocktakeActions(sheet(), { isAdmin: false, canOperate: false }).canCount).toBe(false);
  });

  it("chờ duyệt: vượt ngưỡng chỉ Admin duyệt", () => {
    const submitted = sheet({ status: StocktakeStatus.Submitted, requiresAdmin: true });
    expect(stocktakeActions(submitted, staff)).toMatchObject({ canReview: false, needsAdmin: true });
    expect(stocktakeActions(submitted, admin)).toMatchObject({ canReview: true, needsAdmin: false });
    expect(stocktakeActions({ ...submitted, requiresAdmin: false }, staff).canReview).toBe(true);
  });

  it("số đếm: bỏ ô trống, số nguyên ≥ 0, ít nhất một dòng", () => {
    expect(countLines({ 6: "12", 7: "" })).toEqual([{ productVariantId: 6, countedQuantity: 12 }]);
    expect(countLines({ 6: "0" })).toEqual([{ productVariantId: 6, countedQuantity: 0 }]);
    expect(countLines({ 6: "" })).toHaveProperty("error");
    expect(countLines({ 6: "1.5" })).toHaveProperty("error");
  });

  it("hàng theo hạn bị thừa chưa có hạn → người duyệt phải nhập hạn", () => {
    const line = {
      productVariantId: 6,
      sku: "A",
      productName: "A",
      tracksExpiry: true,
      countedQuantity: 5,
      countedAt: null,
      expiresAt: null,
      bookQuantity: 3,
      variance: 2,
      unitCost: 1,
      varianceValue: 2,
      postedDelta: null,
      supersededByStocktakeId: null,
      lots: [],
      countableLots: [],
    };
    expect(surplusNeedingExpiry(sheet({ lines: [line] }))).toHaveLength(1);
    expect(surplusNeedingExpiry(sheet({ lines: [{ ...line, variance: -1 }] }))).toHaveLength(0);
    expect(surplusNeedingExpiry(sheet({ lines: [{ ...line, tracksExpiry: false }] }))).toHaveLength(0);
  });
});
