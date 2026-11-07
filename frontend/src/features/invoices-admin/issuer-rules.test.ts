import { describe, expect, it } from "vitest";
import {
  EMPTY_ISSUER,
  approvalBlocker,
  changedFields,
  formatField,
  issuerState,
  toUpsertBody,
  type IssuerProfile,
} from "./issuer-rules";

// Đúng dạng GET api/admin/invoice-issuers trên dev (hồ sơ mặc định đã duyệt)
const approved: IssuerProfile = {
  ...EMPTY_ISSUER,
  profileId: 1,
  storeId: null,
  sellerName: "Công ty Live Test",
  sellerTaxCode: "0101234567",
  sellerAddress: "Hà Nội",
  providerCode: null,
  templateCode: "1",
  series: "C26TAA",
  regimeConfirmedAt: "2026-10-29T10:43:34Z",
  regimeConfirmedByUserId: 1020,
  regimeConfirmedByUserName: "ke_toan",
  updatedByUserId: 1,
  updatedByUserName: "admin",
  regimeRuleVersion: "2025-06-01",
  requiredKind: null,
  allowedTimings: [0],
  regimeBasis: "hóa đơn điện tử thường",
  problems: [],
  hasTaxAuthorityAcceptance: true,
  pendingRevision: null,
};

const draft: IssuerProfile = { ...approved, regimeConfirmedAt: null, regimeConfirmedByUserId: null };
const accountant = { id: 1020, isAccountant: true };

describe("hồ sơ người bán", () => {
  it("trạng thái: chưa khai / chờ duyệt / đã duyệt / có bản sửa chờ duyệt", () => {
    expect(issuerState(undefined)).toBe("missing");
    expect(issuerState(draft)).toBe("draft");
    expect(issuerState(approved)).toBe("approved");
    const revision = {
      revisionId: 5,
      proposed: { ...approved, series: "C26TAB" },
      problems: [],
      status: 0,
      proposedByUserId: 1,
      proposedByUserName: "admin",
      proposedAt: "x",
      decidedByUserId: null,
      decidedByUserName: null,
      decidedAt: null,
      decisionNote: null,
    };
    expect(issuerState({ ...approved, pendingRevision: revision })).toBe("revisionPending");
  });

  it("chỉ kế toán khác người khai, đủ chứng từ, hết lỗi mới duyệt được", () => {
    expect(approvalBlocker(draft, accountant)).toBeNull();
    expect(approvalBlocker(draft, { id: 1, isAccountant: true })).toContain("không tự duyệt");
    expect(approvalBlocker(draft, { id: 9, isAccountant: false })).toContain("kế toán");
    expect(approvalBlocker({ ...draft, hasTaxAuthorityAcceptance: false }, accountant)).toContain("01/TB-ĐKĐT");
    expect(approvalBlocker({ ...draft, problems: ["Ký hiệu sai năm"] }, accountant)).toContain("lỗi");
    expect(approvalBlocker(approved, accountant)).toContain("đã duyệt");
  });

  it("bản sửa: liệt kê trường thay đổi và hiển thị dễ đọc", () => {
    expect(changedFields(approved, { ...approved, series: "C26TAB", sellsDirectlyToConsumers: false })).toEqual([
      "series",
      "sellsDirectlyToConsumers",
    ]);
    expect(formatField("timing", 0)).toBe("Khi giao hàng thành công");
    expect(formatField("sellsDirectlyToConsumers", false)).toBe("Không");
    expect(formatField("providerCode", null)).toBe("—");
  });

  it("body gửi đi: chuỗi rỗng thành null, ký hiệu viết hoa", () => {
    expect(
      toUpsertBody({ ...EMPTY_ISSUER, sellerName: "  Shop A ", series: " c26taa ", providerCode: "" }),
    ).toMatchObject({
      sellerName: "Shop A",
      series: "C26TAA",
      providerCode: null,
      sellerTaxCode: null,
    });
  });
});
