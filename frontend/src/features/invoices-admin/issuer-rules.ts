// Hồ sơ người bán / phát hành hóa đơn (api/admin/invoice-issuers). Admin khai, Kế toán (Accountant, khác người khai) duyệt
// khi đã có thông báo chấp nhận 01/TB-ĐKĐT và không còn lỗi kiểm tự động. Hồ sơ đã duyệt bị khóa: sửa = bản đề xuất chờ duyệt.
// Hàm thuần (có test); backend kiểm lại mọi luật.

export type IssuerFields = {
  sellerName: string | null;
  sellerTaxCode: string | null;
  sellerAddress: string | null;
  providerCode: string | null;
  templateCode: string | null;
  series: string | null;
  kind: number;
  timing: number;
  entityType: number;
  sellsDirectlyToConsumers: boolean;
  annualRevenueAtLeastOneBillion: boolean;
  taxMethod: number;
};

export type IssuerRevision = {
  revisionId: number;
  proposed: IssuerFields;
  problems: string[];
  status: number;
  proposedByUserId: number;
  proposedByUserName: string | null;
  proposedAt: string;
  decidedByUserId: number | null;
  decidedByUserName: string | null;
  decidedAt: string | null;
  decisionNote: string | null;
};

export type IssuerProfile = IssuerFields & {
  profileId: number;
  storeId: number | null;
  regimeConfirmedAt: string | null;
  regimeConfirmedByUserId: number | null;
  regimeConfirmedByUserName: string | null;
  updatedByUserId: number | null;
  updatedByUserName: string | null;
  regimeRuleVersion: string;
  requiredKind: number | null;
  allowedTimings: number[];
  regimeBasis: string;
  problems: string[];
  hasTaxAuthorityAcceptance: boolean;
  pendingRevision: IssuerRevision | null;
};

export type IssuerDocument = {
  documentId: number;
  profileId: number;
  kind: number;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  note: string | null;
  uploadedByUserId: number;
  uploadedAt: string;
  removedAt: string | null;
};

export const INVOICE_KIND: Record<number, string> = { 0: "Hóa đơn điện tử thường", 1: "Khởi tạo từ máy tính tiền" };
export const ISSUE_TIMING: Record<number, string> = {
  0: "Khi giao hàng thành công",
  1: "Ngay khi bán tại quầy",
  2: "Chỉ khi khách yêu cầu",
  3: "Gộp cuối ngày",
};
export const ENTITY_TYPE: Record<number, string> = { 0: "Doanh nghiệp", 1: "Hộ kinh doanh" };
export const TAX_METHOD: Record<number, string> = { 0: "Khấu trừ", 1: "Trực tiếp (tỷ lệ trên doanh thu)" };
export const DOCUMENT_KIND: Record<number, string> = {
  0: "Thông báo chấp nhận 01/TB-ĐKĐT",
  1: "Giấy chứng nhận đăng ký kinh doanh",
  2: "Khác",
};
export const REVISION_STATUS: Record<number, string> = {
  0: "Chờ duyệt",
  1: "Đã duyệt",
  2: "Từ chối",
  3: "Bị thay bằng bản mới",
};

export const FIELD_LABELS: Record<keyof IssuerFields, string> = {
  sellerName: "Tên người bán",
  sellerTaxCode: "Mã số thuế",
  sellerAddress: "Địa chỉ",
  providerCode: "Nhà cung cấp hóa đơn",
  templateCode: "Mẫu số",
  series: "Ký hiệu",
  kind: "Loại hóa đơn",
  timing: "Thời điểm lập",
  entityType: "Loại hình",
  sellsDirectlyToConsumers: "Bán trực tiếp cho người tiêu dùng",
  annualRevenueAtLeastOneBillion: "Doanh thu năm từ 1 tỷ",
  taxMethod: "Phương pháp tính thuế",
};

export type IssuerState = "missing" | "draft" | "approved" | "revisionPending";

export function issuerState(profile: IssuerProfile | undefined): IssuerState {
  if (!profile) return "missing";
  if (profile.pendingRevision) return "revisionPending";
  return profile.regimeConfirmedAt ? "approved" : "draft";
}

// Kế toán duyệt được khi: có vai trò Kế toán, không phải người khai / đề xuất, có bản cần duyệt (hồ sơ nháp hoặc bản sửa),
// đã có thông báo chấp nhận, không còn lỗi. Trả lý do không duyệt được (null = duyệt được) để hiện cho người dùng.
export function approvalBlocker(profile: IssuerProfile, me: { id: number; isAccountant: boolean }): string | null {
  const state = issuerState(profile);
  if (state === "approved") return "Hồ sơ đã duyệt, không có bản sửa chờ duyệt.";
  if (!me.isAccountant) return "Chỉ kế toán (vai trò Accountant) duyệt được hồ sơ.";
  const declarer = state === "revisionPending" ? profile.pendingRevision!.proposedByUserId : profile.updatedByUserId;
  if (declarer === me.id) return "Người khai không tự duyệt hồ sơ của mình.";
  const problems = state === "revisionPending" ? profile.pendingRevision!.problems : profile.problems;
  if (problems.length > 0) return "Còn lỗi cần sửa trước khi duyệt.";
  if (!profile.hasTaxAuthorityAcceptance) return "Cần tải lên thông báo chấp nhận 01/TB-ĐKĐT trước khi duyệt.";
  return null;
}

// Các trường bản đề xuất khác hồ sơ đang dùng (để kế toán xem thay đổi gì)
export function changedFields(current: IssuerFields, proposed: IssuerFields): (keyof IssuerFields)[] {
  return (Object.keys(FIELD_LABELS) as (keyof IssuerFields)[]).filter(
    (key) => (current[key] ?? null) !== (proposed[key] ?? null),
  );
}

export function formatField(key: keyof IssuerFields, value: IssuerFields[keyof IssuerFields]): string {
  if (value === null || value === undefined || value === "") return "—";
  if (typeof value === "boolean") return value ? "Có" : "Không";
  if (key === "kind") return INVOICE_KIND[value as number] ?? String(value);
  if (key === "timing") return ISSUE_TIMING[value as number] ?? String(value);
  if (key === "entityType") return ENTITY_TYPE[value as number] ?? String(value);
  if (key === "taxMethod") return TAX_METHOD[value as number] ?? String(value);
  return String(value);
}

// Form trống cho shop chưa khai: doanh nghiệp, khấu trừ, hóa đơn thường, lập khi giao hàng (đúng với bán online)
export const EMPTY_ISSUER: IssuerFields = {
  sellerName: "",
  sellerTaxCode: "",
  sellerAddress: "",
  providerCode: "",
  templateCode: "",
  series: "",
  kind: 0,
  timing: 0,
  entityType: 0,
  sellsDirectlyToConsumers: true,
  annualRevenueAtLeastOneBillion: false,
  taxMethod: 0,
};

// Body gửi PUT: chuỗi rỗng → null (backend hiểu là bỏ trống)
export function toUpsertBody(fields: IssuerFields): IssuerFields {
  const clean = (v: string | null) => (v && v.trim() ? v.trim() : null);
  return {
    ...fields,
    sellerName: clean(fields.sellerName),
    sellerTaxCode: clean(fields.sellerTaxCode),
    sellerAddress: clean(fields.sellerAddress),
    providerCode: clean(fields.providerCode),
    templateCode: clean(fields.templateCode),
    series: clean(fields.series)?.toUpperCase() ?? null,
  };
}
