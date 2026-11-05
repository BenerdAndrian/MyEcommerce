import { describe, expect, it } from "vitest";
import { TransferStatus, type StockTransfer } from "./transfer-rules";
import {
  TransferLabelStatus,
  parcelBlocker,
  shipsByCarrier,
  showsShippingPanel,
  transferShippingActions,
  type TransferShipping,
} from "./transfer-shipping-rules";

const transfer = (status: number) => ({ status }) as StockTransfer;

const shipping = (patch: Partial<TransferShipping> = {}): TransferShipping => ({
  transferId: 1,
  mode: null,
  labelStatus: TransferLabelStatus.NotQuoted,
  providerCode: null,
  carrier: null,
  service: null,
  rate: null,
  currency: null,
  quotedAt: null,
  purchasedAt: null,
  pickedUpAt: null,
  deliveredAt: null,
  lastError: null,
  rates: [],
  parcels: [],
  ...patch,
});

const rate = { rateId: "GHN:standard", providerCode: "GHN", carrier: "GHN", service: "Hàng nhẹ", rate: 20900, currency: "VND", deliveryDays: 2 };

describe("vận đơn phiếu điều chuyển", () => {
  it("chỉ kho đi (hoặc Admin) lấy giá / mua cho phiếu đã duyệt; mua cần báo giá", () => {
    const approved = transfer(TransferStatus.Approved);
    expect(transferShippingActions(approved, shipping(), true)).toMatchObject({ canQuote: true, canBuy: false });
    expect(transferShippingActions(approved, shipping({ labelStatus: 1, rates: [rate] }), true).canBuy).toBe(true);
    expect(transferShippingActions(approved, shipping({ labelStatus: 1, rates: [rate] }), false)).toMatchObject({
      canQuote: false,
      canBuy: false,
    });
    expect(transferShippingActions(transfer(TransferStatus.Requested), shipping(), true).canQuote).toBe(false);
    // Mua thất bại / đã hủy label → lấy giá lại được
    expect(transferShippingActions(approved, shipping({ labelStatus: TransferLabelStatus.Failed }), true).canQuote).toBe(true);
  });

  it("đang mua → chỉ đối soát; đã mua → hủy khi hãng chưa lấy và phiếu chưa xuất", () => {
    const approved = transfer(TransferStatus.Approved);
    expect(transferShippingActions(approved, shipping({ labelStatus: 2 }), true)).toMatchObject({
      canQuote: false,
      canReconcile: true,
      canVoid: false,
    });
    expect(transferShippingActions(approved, shipping({ labelStatus: 3 }), true).canVoid).toBe(true);
    expect(transferShippingActions(approved, shipping({ labelStatus: 3, pickedUpAt: "x" }), true).canVoid).toBe(false);
    expect(transferShippingActions(transfer(TransferStatus.Shipped), shipping({ labelStatus: 3 }), true).canVoid).toBe(false);
    expect(shipsByCarrier(shipping({ labelStatus: 3 }))).toBe(true);
    expect(shipsByCarrier(shipping({ labelStatus: 5 }))).toBe(false);
  });

  it("kiện nhập tay: khối lượng + kích thước dương, có giới hạn", () => {
    expect(parcelBlocker({ weight: 1200, length: 30, width: 20, height: 10 })).toBeNull();
    expect(parcelBlocker({ weight: 0, length: 30, width: 20, height: 10 })).toContain("Khối lượng");
    expect(parcelBlocker({ weight: 1200, length: 30, width: 0, height: 10 })).toContain("Dài");
    expect(parcelBlocker({ weight: 1200, length: 3000, width: 20, height: 10 })).toContain("1 000");
  });

  it("panel vận đơn: phiếu chờ xuất, hoặc phiếu đã có báo giá / kiện", () => {
    expect(showsShippingPanel(transfer(TransferStatus.Approved), undefined)).toBe(true);
    expect(showsShippingPanel(transfer(TransferStatus.Completed), shipping())).toBe(false);
    expect(showsShippingPanel(transfer(TransferStatus.Shipped), shipping({ labelStatus: 3 }))).toBe(true);
    expect(showsShippingPanel(transfer(TransferStatus.Requested), undefined)).toBe(false);
  });
});
