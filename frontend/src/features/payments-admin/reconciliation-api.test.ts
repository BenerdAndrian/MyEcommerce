import { describe, expect, it } from "vitest";
import { manualCloseBlocker, outcomeText, providerResultHint } from "./reconciliation-api";

describe("outcomeText", () => {
  it("đã trả / chưa trả là kết luận; còn lại giữ nguyên", () => {
    expect(outcomeText("Paid", "00").tone).toBe("success");
    expect(outcomeText("NotPaid", "02").text).toContain("chưa thanh toán");
    expect(outcomeText("Unknown", "timeout").tone).toBe("warning");
  });
});

describe("providerResultHint", () => {
  it("phân biệt lỗi không ký của cổng, chữ ký sai, mất kết nối", () => {
    expect(providerResultHint("Unknown: unsigned gateway error (vnp_ResponseCode 99: Unexpected error)")).toContain(
      "lỗi phía cổng",
    );
    expect(providerResultHint("Unknown: invalid signature (vnp_ResponseCode 00)")).toContain("chữ ký sai");
    expect(providerResultHint("timeout")).toContain("Không liên lạc");
    expect(providerResultHint("NotPaid: 91")).toBeNull();
    expect(providerResultHint(null)).toBeNull();
  });
});

describe("manualCloseBlocker", () => {
  const reason = "Đã kiểm trên cổng: không có giao dịch thành công";
  it("cần lý do đủ dài; đã thanh toán cần TxnRef, mã cổng, số tiền", () => {
    expect(manualCloseBlocker({ kind: "notPaid", reason: "ngắn" })).toContain("lý do");
    expect(manualCloseBlocker({ kind: "notPaid", reason })).toBeNull();
    const paid = {
      kind: "paid" as const,
      transactionId: 12,
      providerTransactionNo: "14512345",
      amount: 100000,
      reason,
    };
    expect(manualCloseBlocker(paid)).toBeNull();
    expect(manualCloseBlocker({ ...paid, transactionId: 0 })).toContain("TxnRef");
    expect(manualCloseBlocker({ ...paid, providerTransactionNo: " " })).toContain("mã giao dịch");
    expect(manualCloseBlocker({ ...paid, amount: 0 })).toContain("số tiền");
  });
});
