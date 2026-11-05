import { describe, expect, it } from "vitest";
import { LIVE_FALLBACK_POLL_MS, keysToRefresh, pollInterval, reconnectDelay } from "./realtime-events";

describe("gợi ý realtime → dữ liệu cần tải lại", () => {
  it("vừa nối: tải lại mọi nhóm realtime phụ trách", () => {
    expect(keysToRefresh("ready", {})).toEqual([
      ["notifications"],
      ["orders"],
      ["after-sales"],
      ["chat"],
      ["warehouse-queue"],
      ["packing"],
      ["admin-after-sales"],
      ["stock-transfers"],
      ["admin-stock"],
      ["replenishment"],
    ]);
  });

  it("thông báo, đơn, đổi trả, chat", () => {
    expect(keysToRefresh("notification", {})).toEqual([["notifications"]]);
    expect(keysToRefresh("changed", { entity: "order", id: 7 })).toEqual([["orders"]]);
    expect(keysToRefresh("changed", { entity: "afterSale", id: 3 })).toEqual([
      ["after-sales"],
      ["admin-after-sales"],
      ["orders"],
    ]);
    expect(keysToRefresh("changed", { entity: "warehouseOrder", id: 9 })).toEqual([["warehouse-queue"], ["packing"]]);
    expect(keysToRefresh("changed", { entity: "shipment", id: 4 })).toEqual([["packing"], ["admin-after-sales"]]);
    expect(keysToRefresh("changed", { entity: "stockTransfer", id: 1 })).toEqual([
      ["stock-transfers"],
      ["admin-stock"],
      ["replenishment"],
    ]);
    expect(keysToRefresh("changed", { entity: "replenishment", id: 2 })).toEqual([["replenishment"]]);
    expect(keysToRefresh("changed", { entity: "khác" })).toEqual([]);
    expect(keysToRefresh("changed", null)).toEqual([]);
    expect(keysToRefresh("chat", { conversationId: 1 })).toEqual([["chat"]]);
  });

  it("đang sống thì hỏi lại thưa, không bao giờ dày hơn khi mất kênh", () => {
    expect(pollInterval(false, 8_000)).toBe(8_000);
    expect(pollInterval(true, 8_000)).toBe(LIVE_FALLBACK_POLL_MS);
    expect(pollInterval(true, 10 * 60_000)).toBe(10 * 60_000);
  });

  it("nối lại lùi dần, tối đa 2 phút", () => {
    expect([0, 1, 2, 3].map(reconnectDelay)).toEqual([5_000, 10_000, 20_000, 40_000]);
    expect(reconnectDelay(10)).toBe(120_000);
  });
});
