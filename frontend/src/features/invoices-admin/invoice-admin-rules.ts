import type { StatusMap } from "@/components/common/data-display";

// Hóa đơn điện tử bán hàng (kế toán: Admin / Accountant). Trạng thái khớp enum backend; nút nào hiện theo đúng luật
// của SalesInvoiceService / SalesInvoiceAdjustmentService (backend vẫn kiểm lại). Hàm thuần, có test.

export const InvoiceStatus = { Pending: 0, Issuing: 1, Issued: 2, Failed: 3, Cancelled: 4 } as const;
export const INVOICE_STATUS: StatusMap<number> = {
  0: { label: "Chờ phát hành", tone: "warning" },
  1: { label: "Đang phát hành", tone: "info" },
  2: { label: "Đã phát hành", tone: "success" },
  3: { label: "Lỗi", tone: "danger" },
  4: { label: "Đã hủy", tone: "neutral" },
};

export const AdjustmentStatus = {
  Pending: 0,
  Issuing: 1,
  Issued: 2,
  Failed: 3,
  ManualRequired: 4,
  ManualDone: 5,
} as const;
export const ADJUSTMENT_STATUS: StatusMap<number> = {
  0: { label: "Chờ lập", tone: "warning" },
  1: { label: "Đang lập", tone: "info" },
  2: { label: "Đã lập", tone: "success" },
  3: { label: "Lỗi, sẽ thử lại", tone: "danger" },
  4: { label: "Cần làm tay", tone: "danger" },
  5: { label: "Đã làm tay", tone: "success" },
};
export const ADJUSTMENT_KIND: Record<number, string> = { 0: "Điều chỉnh giảm", 1: "Thay thế" };
export const BUYER_TYPE: Record<number, string> = { 0: "Cá nhân", 1: "Công ty" };

export type InvoiceLine = {
  name: string;
  sku: string | null;
  quantity: number;
  amount: number;
  isGift: boolean;
  vatRatePercent: number;
  notSubjectToVat: boolean;
  amountBeforeTax: number;
  taxAmount: number;
};

export type SalesInvoice = {
  invoiceId: number;
  orderId: number;
  reference: string;
  status: number;
  providerCode: string | null;
  invoiceNo: string | null;
  series: string | null;
  lookupCode: string | null;
  issuedAt: string | null;
  currency: string;
  totalAmount: number;
  amountBeforeTax: number;
  taxAmount: number;
  buyerType: number;
  buyerName: string;
  buyerTaxCode: string | null;
  buyerAddress: string | null;
  buyerEmail: string | null;
  lines: InvoiceLine[];
  attempts: number;
  nextAttemptAt: string | null;
  lastError: string | null;
  reviewRequiredAt: string | null;
  adjustmentRequiredAt: string | null;
  cancelledAt: string | null;
  cancelReason: string | null;
  createdAt: string;
};

export type InvoiceAdjustment = {
  adjustmentId: number;
  salesInvoiceId: number;
  kind: number;
  refundId: number | null;
  reference: string;
  reason: string;
  status: number;
  totalAmount: number;
  amountBeforeTax: number;
  taxAmount: number;
  lines: InvoiceLine[];
  attempts: number;
  lastError: string | null;
  invoiceNo: string | null;
  issuedAt: string | null;
  manualRequiredAt: string | null;
  reminderCount: number;
  manualResolvedAt: string | null;
  manualNote: string | null;
  createdAt: string;
};

// Việc kế toán cần xem (cùng điều kiện lọc "Cần xử lý" của backend)
export function attentionReasons(invoice: SalesInvoice): string[] {
  const reasons: string[] = [];
  if (invoice.status === InvoiceStatus.Failed) reasons.push("Phát hành lỗi");
  if (invoice.reviewRequiredAt) reasons.push("Nhà cung cấp từ chối / quá số lần thử — cần kiểm tra dữ liệu");
  if (invoice.adjustmentRequiredAt) reasons.push("Có hoàn tiền sau khi phát hành — cần hóa đơn điều chỉnh");
  return reasons;
}

export function invoiceActions(invoice: SalesInvoice) {
  const unissued = invoice.status === InvoiceStatus.Pending || invoice.status === InvoiceStatus.Failed;
  return {
    canRetry: unissued,
    canEditBuyer: unissued,
    canCancel: invoice.status !== InvoiceStatus.Cancelled && invoice.status !== InvoiceStatus.Issuing,
    canReplace: invoice.status === InvoiceStatus.Issued,
  };
}

export function adjustmentActions(adjustment: InvoiceAdjustment) {
  return {
    canRetry: adjustment.status === AdjustmentStatus.Failed || adjustment.status === AdjustmentStatus.ManualRequired,
    canResolve: adjustment.status === AdjustmentStatus.ManualRequired,
  };
}

// Bộ lọc trên URL: ?view=attention|all&status=&order=&page=
export type InvoiceQuery = { attention: boolean; status?: number; orderId?: number; page: number };

export function parseInvoiceQuery(params: { get(name: string): string | null }): InvoiceQuery {
  const status = Number(params.get("status"));
  const orderId = Number(params.get("order"));
  const page = Number(params.get("page"));
  return {
    attention: params.get("view") !== "all",
    status: params.get("status") !== null && Object.hasOwn(INVOICE_STATUS, status) ? status : undefined,
    orderId: Number.isSafeInteger(orderId) && orderId > 0 ? orderId : undefined,
    page: Number.isSafeInteger(page) && page > 0 ? page : 1,
  };
}

export function invoicesHref(query: InvoiceQuery, patch: Partial<InvoiceQuery>): string {
  const next = { ...query, ...patch, page: patch.page ?? 1 };
  const params = new URLSearchParams();
  if (!next.attention) params.set("view", "all");
  if (next.status !== undefined) params.set("status", String(next.status));
  if (next.orderId) params.set("order", String(next.orderId));
  if (next.page > 1) params.set("page", String(next.page));
  return `/admin/invoices${params.size ? `?${params}` : ""}`;
}
