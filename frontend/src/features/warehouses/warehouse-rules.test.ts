import { describe, expect, it } from "vitest";
import type { AdminWarehouse } from "./warehouse-api";
import { deliveryReadiness, needsLocation, parseCoordinate } from "./warehouse-rules";

const existing: AdminWarehouse = {
  warehouseID: 1,
  warehouseName: "Kho HCM",
  addressDetail: "12 Lê Lợi",
  contactPhone: "0901234567",
  provinceId: 79,
  provinceName: "TP HCM",
  wardId: 26734,
  wardName: "Bến Nghé",
  countryId: 243,
  countryName: "Việt Nam",
  latitude: 10.77,
  longitude: 106.7,
  isActive: true,
  acceptsOnlineOrders: true,
};

describe("needsLocation", () => {
  it("always needs a location for a new warehouse", () => {
    expect(needsLocation(null, { provinceId: 79, wardId: 1, addressDetail: "x" })).toBe(true);
  });

  it("keeps the location when only spacing changes, needs it when the address changes", () => {
    const same = { provinceId: 79, wardId: 26734, addressDetail: " 12 Lê Lợi " };
    expect(needsLocation(existing, same)).toBe(false);
    expect(needsLocation(existing, { ...same, wardId: 26735 })).toBe(true);
    expect(needsLocation({ ...existing, latitude: null }, same)).toBe(true);
  });
});

describe("parseCoordinate", () => {
  it("accepts decimal comma and rejects out-of-range values", () => {
    expect(parseCoordinate("10,7769", "lat")).toBe(10.7769);
    expect(parseCoordinate("120", "lat")).toBeNull();
    expect(parseCoordinate("", "lng")).toBeNull();
  });
});

describe("deliveryReadiness", () => {
  const ghn = { isEnabled: true, isProviderActive: true, hasAdapter: true, isConfigured: true };
  it("cần phương thức giao đang bật và một hãng dùng được", () => {
    expect(deliveryReadiness([], [ghn])).toBe("noMethod");
    expect(deliveryReadiness([{ isActive: false }], [ghn])).toBe("noMethod");
    expect(deliveryReadiness([{ isActive: true }], [])).toBe("noCarrier");
    expect(deliveryReadiness([{ isActive: true }], [{ ...ghn, isConfigured: false }])).toBe("noCarrier");
    expect(deliveryReadiness([{ isActive: true }], [ghn])).toBe("ready");
  });
});
