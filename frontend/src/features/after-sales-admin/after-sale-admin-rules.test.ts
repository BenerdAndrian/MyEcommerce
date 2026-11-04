import { describe, expect, it } from "vitest";
import { AfterSaleType, InspectionStatus, RequestStatus, ReturnMethod } from "@/features/after-sales/after-sale-rules";
import { PaymentStatus } from "@/features/orders/payment-status";
import { adminAfterSalesHref, parseAdminAfterSaleFilters } from "./after-sale-admin-filters";
import {
  adminAfterSaleActions,
  canVoidLabel,
  ShipmentPurpose,
  tabStatuses,
  type AdminActionInput,
} from "./after-sale-admin-rules";

const base: AdminActionInput = {
  type: AfterSaleType.Return,
  status: RequestStatus.Approved,
  inspectionStatus: InspectionStatus.Pending,
  returnMethod: ReturnMethod.Carrier,
  receivingWarehouseId: null,
  returnHandedOverAt: null,
  returnReceivedAt: null,
  sendBackShippingAmount: null,
  shipments: [],
  payments: [],
};
const on = (input: Partial<AdminActionInput>) =>
  Object.entries(adminAfterSaleActions({ ...base, ...input }))
    .filter(([, value]) => value)
    .map(([key]) => key)
    .sort();

describe("adminAfterSaleActions", () => {
  it("chờ duyệt: chỉ duyệt / từ chối", () => {
    expect(on({ status: RequestStatus.Pending })).toEqual(["review"]);
  });

  it("đã duyệt, hãng tới lấy, chưa có vận đơn: tạo vận đơn, bàn giao, đóng", () => {
    expect(on({})).toEqual(["closeNotReturned", "handover", "prepareReturnShipment"]);
  });

  it("có vận đơn trả + kho nhận: không tạo lại; nhận hàng được; vận đơn đã hủy thì tạo lại được", () => {
    const shipments = [{ purpose: ShipmentPurpose.Return, status: 2 }];
    expect(on({ shipments, receivingWarehouseId: 1 })).toEqual(["closeNotReturned", "handover", "receive"]);
    expect(on({ shipments: [{ purpose: ShipmentPurpose.Return, status: 11 }] })).toContain("prepareReturnShipment");
  });

  it("tự gửi: không tạo vận đơn; mang tới cửa hàng: không bàn giao / nhận ở kho", () => {
    expect(on({ returnMethod: ReturnMethod.SelfShip })).not.toContain("prepareReturnShipment");
    expect(on({ returnMethod: ReturnMethod.InStore, receivingWarehouseId: 1 })).toEqual(["closeNotReturned"]);
  });

  it("đã nhận: kiểm hàng; không còn đóng / bàn giao", () => {
    expect(on({ receivingWarehouseId: 1, returnHandedOverAt: "x", returnReceivedAt: "x" })).toEqual(["inspect"]);
  });

  it("trả hàng đạt: hoàn add-on + ghi bù hoàn tiền; đổi hàng đạt: tạo hàng đổi khi không còn khoản chờ trả", () => {
    const received = { returnReceivedAt: "x", inspectionStatus: InspectionStatus.Approved } as const;
    expect(on(received)).toEqual(["addOnRefunds", "refundObligation"]);
    const exchange = { ...received, type: AfterSaleType.Exchange };
    expect(on(exchange)).toEqual(["addOnRefunds", "replacement"]);
    expect(on({ ...exchange, payments: [{ purpose: 5, status: PaymentStatus.Pending }] })).toEqual(["addOnRefunds"]);
    expect(on({ ...exchange, shipments: [{ purpose: ShipmentPurpose.Replacement, status: 0 }] })).toEqual(["addOnRefunds"]);
  });

  it("không đạt: báo phí → khách trả → gửi trả lại một lần", () => {
    const rejected = { returnReceivedAt: "x", inspectionStatus: InspectionStatus.Rejected } as const;
    expect(on(rejected)).toEqual(["quoteSendBack"]);
    expect(on({ ...rejected, sendBackShippingAmount: 50000 })).toEqual([]);
    const paid = { ...rejected, sendBackShippingAmount: 50000, payments: [{ purpose: 2, status: PaymentStatus.Paid }] };
    expect(on(paid)).toEqual(["sendBack"]);
    expect(on({ ...paid, shipments: [{ purpose: ShipmentPurpose.SendBack, status: 1 }] })).toEqual([]);
  });

  it("yêu cầu đã đóng: không còn nút nào", () => {
    for (const status of [RequestStatus.Completed, RequestStatus.Declined, RequestStatus.Cancelled, RequestStatus.ClosedNotReturned])
      expect(on({ status })).toEqual([]);
  });
});

describe("canVoidLabel", () => {
  it("chỉ khi đã mua nhãn và hãng chưa lấy hàng", () => {
    expect(canVoidLabel({ labelPurchaseStatus: 0, status: 2 })).toBe(true);
    expect(canVoidLabel({ labelPurchaseStatus: 0, status: 3 })).toBe(false);
    expect(canVoidLabel({ labelPurchaseStatus: 5, status: 2 })).toBe(false);
  });
});

describe("bộ lọc URL", () => {
  const params = (text: string) => new URLSearchParams(text);

  it("mặc định tab Chờ duyệt; giá trị lạ bị bỏ", () => {
    expect(parseAdminAfterSaleFilters(params("tab=x&type=5&page=-1"))).toEqual({ tab: "pending", type: undefined, search: undefined, page: 1 });
    expect(tabStatuses("all").statuses).toEqual([]);
    expect(tabStatuses("open").statuses).toEqual([RequestStatus.Approved]);
  });

  it("đổi bộ lọc về trang 1, không ghi giá trị mặc định", () => {
    const current = parseAdminAfterSaleFilters(params("tab=open&type=1&q=12&page=3"));
    expect(current).toEqual({ tab: "open", type: 1, search: "12", page: 3 });
    expect(adminAfterSalesHref(current, { type: undefined })).toBe("/admin/after-sales?tab=open&q=12");
    expect(adminAfterSalesHref(current, { tab: "pending", search: undefined, type: undefined })).toBe("/admin/after-sales");
    expect(adminAfterSalesHref(current, { page: 2 })).toBe("/admin/after-sales?tab=open&type=1&q=12&page=2");
  });
});
