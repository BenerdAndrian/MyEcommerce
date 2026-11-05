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

// ops: cờ backend tính cho người đang xem (vận hành kho đi / kho đến)
const transfer = (status: number, lines = [line()], ops = { from: false, to: false }): StockTransfer => ({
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
  canOperateFrom: ops.from,
  canOperateTo: ops.to,
  lines,
  events: [{ action: 0, userId: 7, userName: "kho_hcm", at: "2026-11-05T00:00:00Z", note: null }],
});

const admin = { userId: 1, isAdmin: true };
const hcmStaff = { userId: 7, isAdmin: false };
const hnStaff = { userId: 8, isAdmin: false };
// Nhân viên kho HCM (kho đi) / kho HN (kho đến) — backend trả cờ vận hành tương ứng; Admin không được phân công → cả hai false
const FROM = { from: true, to: false };
const TO = { from: false, to: true };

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
    expect(transferActions(transfer(TransferStatus.Approved, undefined, FROM), hcmStaff).canShip).toBe(true);
    expect(transferActions(transfer(TransferStatus.Approved, undefined, TO), hnStaff).canShip).toBe(false);
    // Admin không được phân công kho đi → không có nút xuất (backend trả 403)
    expect(transferActions(transfer(TransferStatus.Approved), admin).canShip).toBe(false);
    const inTransit = [line({ shippedQuantity: 5, inTransitQuantity: 5 })];
    expect(transferActions(transfer(TransferStatus.Shipped, inTransit, TO), hnStaff)).toMatchObject({
      canReceive: true,
      canResolve: false,
    });
    expect(transferActions(transfer(TransferStatus.Shipped, inTransit, FROM), hcmStaff).canReceive).toBe(false);
    expect(transferActions(transfer(TransferStatus.Shipped, inTransit), admin)).toMatchObject({
      canReceive: false,
      canResolve: true,
    });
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
