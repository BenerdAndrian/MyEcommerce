import { describe, expect, it } from "vitest";
import {
  TransferStatus,
  createBlocker,
  quantityLines,
  transferActions,
  type StockTransfer,
  type TransferLine,
} from "./transfer-rules";

const line = (patch: Partial<TransferLine> = {}): TransferLine => ({
  productVariantId: 6,
  sku: "DEV-CASE-01",
  productName: "Ốp lưng",
  quantity: 5,
  shippedQuantity: 0,
  receivedQuantity: 0,
  lostQuantity: 0,
  inTransitQuantity: 0,
  note: null,
  ...patch,
});

const transfer = (status: number, lines = [line()]): StockTransfer => ({
  transferId: 1,
  code: "DC000001",
  fromWarehouseId: 1,
  fromWarehouseName: "Kho HCM",
  toWarehouseId: 2,
  toWarehouseName: "Kho HN",
  status,
  reason: null,
  requestedAt: "2026-11-05T00:00:00Z",
  approvedAt: null,
  shippedAt: null,
  shippingNote: null,
  shippingMode: null,
  completedAt: null,
  closeReason: null,
  lines,
  events: [{ action: 0, userId: 7, userName: "kho_hcm", at: "2026-11-05T00:00:00Z", note: null }],
});

const admin = { userId: 1, isAdmin: true, operableWarehouseIds: [] };
const hcmStaff = { userId: 7, isAdmin: false, operableWarehouseIds: [1] };
const hnStaff = { userId: 8, isAdmin: false, operableWarehouseIds: [2] };

describe("điều chuyển kho", () => {
  it("chỉ Admin duyệt / từ chối; người đề xuất hủy phiếu chưa duyệt, phiếu đã duyệt chỉ Admin hủy", () => {
    expect(transferActions(transfer(TransferStatus.Requested), admin)).toMatchObject({
      canApprove: true,
      canReject: true,
      canCancel: true,
    });
    expect(transferActions(transfer(TransferStatus.Requested), hcmStaff)).toMatchObject({
      canApprove: false,
      canCancel: true,
    });
    expect(transferActions(transfer(TransferStatus.Requested), hnStaff).canCancel).toBe(false);
    expect(transferActions(transfer(TransferStatus.Approved), hcmStaff).canCancel).toBe(false);
    expect(transferActions(transfer(TransferStatus.Approved), admin).canCancel).toBe(true);
  });

  it("kho đi xuất phiếu đã duyệt; kho đến nhận khi còn hàng đang chuyển; Admin ghi mất / hỏng", () => {
    expect(transferActions(transfer(TransferStatus.Approved), hcmStaff).canShip).toBe(true);
    expect(transferActions(transfer(TransferStatus.Approved), hnStaff).canShip).toBe(false);
    const shipped = transfer(TransferStatus.Shipped, [line({ shippedQuantity: 5, inTransitQuantity: 5 })]);
    expect(transferActions(shipped, hnStaff)).toMatchObject({ canReceive: true, canResolve: false });
    expect(transferActions(shipped, hcmStaff).canReceive).toBe(false);
    expect(transferActions(shipped, admin).canResolve).toBe(true);
    const done = transfer(TransferStatus.Discrepancy, [line({ shippedQuantity: 5, receivedQuantity: 5 })]);
    expect(transferActions(done, admin)).toMatchObject({ canReceive: false, canResolve: false });
  });

  it("dòng số lượng: giới hạn theo tối đa, bỏ dòng 0, rỗng → lỗi", () => {
    const lines = [line(), line({ productVariantId: 7, quantity: 2 })];
    expect(quantityLines(lines, { 6: 9, 7: 0 }, (l) => l.quantity, "rỗng")).toEqual([
      { productVariantId: 6, quantity: 5 },
    ]);
    expect(quantityLines(lines, {}, (l) => l.quantity, "rỗng")).toEqual({ error: "rỗng" });
  });

  it("phiếu mới: hai kho khác nhau, có dòng, số > 0, không trùng", () => {
    const ok = { fromWarehouseId: 1, toWarehouseId: 2, lines: [{ productVariantId: 6, quantity: 1 }] };
    expect(createBlocker(ok)).toBeNull();
    expect(createBlocker({ ...ok, toWarehouseId: 1 })).toContain("khác nhau");
    expect(createBlocker({ ...ok, lines: [] })).toContain("ít nhất");
    expect(createBlocker({ ...ok, lines: [{ productVariantId: 6, quantity: 0 }] })).toContain("lớn hơn 0");
    expect(createBlocker({ ...ok, lines: [...ok.lines, ...ok.lines] })).toContain("trùng");
  });
});
