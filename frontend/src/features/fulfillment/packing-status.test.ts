import { describe, expect, it } from "vitest";
import {
  ALL_WAREHOUSE_STATUSES,
  LabelStatus,
  canBuyLabel,
  canVoidLabel,
  itemScanLabel,
  parcelScanBadge,
  queueQuery,
  shipmentEditable,
  uniqueRates,
} from "./packing-status";

describe("packing permissions", () => {
  it("edits only while packing and without a carrier label", () => {
    expect(shipmentEditable({ packingStatus: 0, labelPurchaseStatus: LabelStatus.NotPurchased })).toBe(true);
    expect(shipmentEditable({ packingStatus: 1, labelPurchaseStatus: LabelStatus.NotPurchased })).toBe(false);
    expect(shipmentEditable({ packingStatus: 0, labelPurchaseStatus: LabelStatus.InProgress })).toBe(false);
  });

  it("buys a label after packing is confirmed unless one is held", () => {
    expect(canBuyLabel({ packingStatus: 1, labelPurchaseStatus: LabelStatus.NotPurchased })).toBe(true);
    expect(canBuyLabel({ packingStatus: 1, labelPurchaseStatus: LabelStatus.NeedsReplacement })).toBe(true);
    expect(canBuyLabel({ packingStatus: 1, labelPurchaseStatus: LabelStatus.Purchased })).toBe(false);
    expect(canBuyLabel({ packingStatus: 0, labelPurchaseStatus: LabelStatus.NotPurchased })).toBe(false);
  });
});

describe("hàng đợi kho", () => {
  it("tab việc cần làm cũ nhất trước, tab lịch sử mới nhất trước", () => {
    expect(queueQuery("todo", undefined)).toEqual({ statuses: [0, 1], newestFirst: false });
    expect(queueQuery("open", undefined)).toEqual({ statuses: [], newestFirst: false });
    expect(queueQuery("shipping", undefined)).toEqual({ statuses: [4, 5, 6, 7], newestFirst: true });
    expect(queueQuery("closed", undefined).statuses).toEqual([8, 9, 10, 11, 12, 13, 14]);
  });

  it("tìm theo mã đơn: mọi trạng thái, không phụ thuộc tab", () => {
    expect(queueQuery("todo", "9114")).toEqual({ statuses: ALL_WAREHOUSE_STATUSES, newestFirst: true });
    expect(ALL_WAREHOUSE_STATUSES).toHaveLength(16);
  });
});

describe("giá mua nhãn", () => {
  it("một dòng mỗi rateId (cùng giá hãng gắn vào nhiều cách giao), giữ thứ tự", () => {
    const rates = [
      { rateId: "GHN:standard", method: 0 },
      { rateId: "GHN:standard", method: 2 },
      { rateId: "GHN:heavy", method: 0 },
    ];
    expect(uniqueRates(rates)).toEqual([rates[0], rates[2]]);
  });
});

describe("packing scan display", () => {
  const item = (quantity: number, scannedQuantity: number) => ({ quantity, scannedQuantity });

  it("hides scan progress when scanning is optional and has not started", () => {
    expect(itemScanLabel(item(10, 0), false)).toBeNull();
    expect(parcelScanBadge({ scanComplete: false, items: [item(10, 0)] }, false)).toBeNull();
  });

  it("shows progress once scanning starts or when the shop requires it", () => {
    expect(itemScanLabel(item(10, 3), false)).toEqual({ text: "đã quét 3/10", done: false });
    expect(itemScanLabel(item(10, 0), true)).toEqual({ text: "đã quét 0/10", done: false });
    expect(itemScanLabel(item(1, 1), false)?.done).toBe(true);
    expect(parcelScanBadge({ scanComplete: false, items: [item(10, 0)] }, true)?.label).toBe("Chưa quét");
    expect(parcelScanBadge({ scanComplete: false, items: [item(10, 2), item(1, 0)] }, false)?.label).toBe("Đang quét");
    expect(parcelScanBadge({ scanComplete: true, items: [item(1, 1)] }, false)?.tone).toBe("success");
  });
});

describe("canVoidLabel", () => {
  it("only a purchased label can be voided (carrier pickup is checked by the backend)", () => {
    expect(canVoidLabel({ labelPurchaseStatus: LabelStatus.Purchased })).toBe(true);
    for (const status of [LabelStatus.NotPurchased, LabelStatus.Voided, LabelStatus.InProgress, LabelStatus.Failed])
      expect(canVoidLabel({ labelPurchaseStatus: status })).toBe(false);
  });
});
