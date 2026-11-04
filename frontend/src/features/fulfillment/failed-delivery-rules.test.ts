import { describe, expect, it } from "vitest";
import {
  ParcelStatus,
  defaultReceipt,
  resolveBlocker,
  setDamaged,
  shipmentActions,
  type FailedDelivery,
  type FailedShipment,
} from "./failed-delivery-rules";

const shipment = (statuses: number[], receivedBack = false): FailedShipment => ({
  shipmentId: 1,
  warehouseId: 1,
  providerCode: "GHN",
  receivedBack,
  parcels: statuses.map((status, i) => ({
    parcelId: i + 1,
    status,
    trackingCode: `L${i}`,
    items: [{ orderItemId: 10, good: 2, damaged: 0, productName: "Tạ tay", sku: "DEV-DB" }],
  })),
});

const order = (shipments: FailedShipment[], resolved = false): FailedDelivery => ({
  orderId: 7,
  orderStatus: 16,
  resolved,
  shipments,
  actions: [],
  lastCarrierResults: [],
});

describe("giao không thành công", () => {
  it("thao tác theo trạng thái kiện", () => {
    expect(shipmentActions(shipment([ParcelStatus.DeliveryFailed]))).toEqual({
      hasFailure: true,
      canRedeliver: true,
      canReturn: true,
      canReceive: true,
    });
    expect(shipmentActions(shipment([ParcelStatus.Returned]))).toMatchObject({ canRedeliver: false, canReceive: true });
    expect(shipmentActions(shipment([ParcelStatus.Returned], true))).toMatchObject({
      canReturn: false,
      canReceive: false,
    });
    expect(shipmentActions(shipment([ParcelStatus.Delivered])).hasFailure).toBe(false);
  });

  it("chốt tiền chỉ khi hết kiện thất bại và đã nhận lại hàng", () => {
    expect(resolveBlocker(order([shipment([ParcelStatus.DeliveryFailed])]))).toContain("chưa nhận lại");
    expect(resolveBlocker(order([shipment([ParcelStatus.Returned])]))).toBe("Chưa nhận lại hàng hoàn của đơn này.");
    expect(resolveBlocker(order([shipment([ParcelStatus.Returned], true)]))).toBeNull();
    expect(resolveBlocker(order([shipment([ParcelStatus.Returned], true)], true))).toContain("đã được chốt");
  });

  it("phiếu nhận lại gộp theo dòng đơn, mặc định tất cả tốt; đổi số hỏng giữ đúng tổng", () => {
    const lines = defaultReceipt(shipment([ParcelStatus.DeliveryFailed, ParcelStatus.Returned]));
    expect(lines).toEqual([{ orderItemId: 10, good: 4, damaged: 0, productName: "Tạ tay", sku: "DEV-DB" }]);
    expect(setDamaged(lines, 10, 1)[0]).toMatchObject({ good: 3, damaged: 1 });
    expect(setDamaged(lines, 10, 9)[0]).toMatchObject({ good: 0, damaged: 4 });
    expect(setDamaged(lines, 10, -2)[0]).toMatchObject({ good: 4, damaged: 0 });
  });
});
