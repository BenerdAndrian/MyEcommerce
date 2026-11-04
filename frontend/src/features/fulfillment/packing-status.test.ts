import { describe, expect, it } from "vitest";
import { LabelStatus, canBuyLabel, shipmentEditable } from "./packing-status";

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
