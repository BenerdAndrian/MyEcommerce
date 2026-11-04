import { describe, expect, it } from "vitest";
import { refundActions, refundReasonText, refundTab, RefundStatus } from "./refund-rules";

const on = (status: number, providerRequestId: string | null = null) =>
  Object.entries(refundActions({ status, providerRequestId }))
    .filter(([, v]) => v)
    .map(([k]) => k)
    .sort();

describe("refundActions", () => {
  it("chờ duyệt: duyệt hoặc hủy; chưa xác nhận hoàn được", () => {
    expect(on(RefundStatus.Pending)).toEqual(["approve", "cancel"]);
  });
  it("đã duyệt: gửi cổng, hoàn tay rồi nhập mã, hoặc hủy", () => {
    expect(on(RefundStatus.Approved)).toEqual(["cancel", "complete", "submit"]);
  });
  it("đã gửi cổng có mã lệnh: chỉ đối soát hoặc xác nhận — không đánh thất bại tay", () => {
    expect(on(RefundStatus.SubmittedToProvider, "REQ1")).toEqual(["complete", "reconcile"]);
    expect(on(RefundStatus.ProviderAccepted, "REQ1")).toEqual(["complete", "reconcile"]);
  });
  it("thất bại: duyệt lại hoặc hủy; xong / hủy: không còn nút", () => {
    expect(on(RefundStatus.Failed)).toEqual(["approve", "cancel"]);
    expect(on(RefundStatus.Completed)).toEqual([]);
    expect(on(RefundStatus.Cancelled)).toEqual([]);
  });
});

describe("nhãn + tab", () => {
  it("mọi lý do của backend có nhãn; lạ thì hiện số", () => {
    for (let reason = 0; reason <= 13; reason++) expect(refundReasonText(reason)).not.toMatch(/^Lý do/);
    expect(refundReasonText(99)).toBe("Lý do 99");
  });
  it("tab lạ → Cần xử lý", () => {
    expect(refundTab("x").key).toBe("open");
    expect(refundTab("failed").statuses).toEqual([RefundStatus.Failed]);
  });
});
