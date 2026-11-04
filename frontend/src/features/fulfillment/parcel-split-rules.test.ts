import { describe, expect, it } from "vitest";
import { mergeBlocker, splitParcelItems, splitShipmentBody } from "./parcel-split-rules";

const parcel = (parcelId: number, isOversized = false) => ({
  parcelId,
  isOversized,
  items: [
    { productVariantId: 6, quantity: 3 },
    { productVariantId: 7, quantity: 1 },
  ],
});

describe("tách / gộp kiện", () => {
  it("tách kiện: số lượng bị giới hạn theo kiện, không rỗng, không lấy hết", () => {
    expect(splitParcelItems(parcel(1), { 6: 2 })).toEqual({ items: [{ productVariantId: 6, quantity: 2 }] });
    expect(splitParcelItems(parcel(1), { 6: 9 })).toEqual({ items: [{ productVariantId: 6, quantity: 3 }] });
    expect(splitParcelItems(parcel(1), {})).toHaveProperty("error");
    expect(splitParcelItems(parcel(1), { 6: 3, 7: 1 })).toHaveProperty("error");
  });

  it("gộp kiện: ≥ 2 kiện cùng loại", () => {
    const parcels = [parcel(1), parcel(2), parcel(3, true)];
    expect(mergeBlocker(parcels, [1])).toContain("ít nhất 2");
    expect(mergeBlocker(parcels, [1, 3])).toContain("cồng kềnh");
    expect(mergeBlocker(parcels, [1, 2])).toBeNull();
  });

  it("tách lô: chuyển nguyên kiện, lô cũ còn kiện", () => {
    const parcels = [parcel(1), parcel(2)];
    expect(splitShipmentBody(parcels, [2])).toEqual({ parcels: [{ parcelId: 2, items: parcel(2).items }] });
    expect(splitShipmentBody(parcels, [1, 2])).toHaveProperty("error");
    expect(splitShipmentBody(parcels, [])).toHaveProperty("error");
  });
});
