import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { api } from "@/lib/api/client";
import {
  AdjustmentStatus,
  InvoiceStatus,
  adjustmentActions,
  attentionReasons,
  invoiceActions,
  invoicesHref,
  parseInvoiceQuery,
  type InvoiceAdjustment,
  type SalesInvoice,
} from "./invoice-admin-rules";
import { InvoiceDetail } from "./invoice-detail";

// Đúng dạng GET api/admin/sales-invoices/{id} trên dev (hóa đơn 7071, nhà cung cấp giả)
const issued: SalesInvoice = {
  invoiceId: 7071,
  orderId: 9114,
  reference: "ORDER-9114",
  status: 2,
  providerCode: "Fake",
  invoiceNo: "0000002",
  series: "1C26TFK",
  lookupCode: "FAKE-ORDER-9114",
  issuedAt: "2026-11-01T17:17:39Z",
  currency: "VND",
  totalAmount: 1310900,
  amountBeforeTax: 1191727,
  taxAmount: 119173,
  buyerType: 0,
  buyerName: "Khách AN",
  buyerTaxCode: null,
  buyerAddress: "12 Lê Lợi",
  buyerEmail: "e2e_cus_an@e2e.local",
  lines: [
    {
      name: "E2E Tai nghe Bluetooth Aria",
      sku: "E2E-ARIA-BLK",
      quantity: 1,
      amount: 1290000,
      isGift: false,
      vatRatePercent: 10,
      notSubjectToVat: false,
      amountBeforeTax: 1172727,
      taxAmount: 117273,
    },
    {
      name: "Phí giao hàng",
      sku: null,
      quantity: 1,
      amount: 20900,
      isGift: false,
      vatRatePercent: 10,
      notSubjectToVat: false,
      amountBeforeTax: 19000,
      taxAmount: 1900,
    },
  ],
  attempts: 1,
  nextAttemptAt: null,
  lastError: null,
  reviewRequiredAt: null,
  adjustmentRequiredAt: null,
  cancelledAt: null,
  cancelReason: null,
  createdAt: "2026-11-01T17:17:30Z",
};

const manualAdjustment: InvoiceAdjustment = {
  adjustmentId: 3,
  salesInvoiceId: 7071,
  kind: 0,
  refundId: 9,
  reference: "ORDER-9114-ADJ-R9",
  reason: "Hoàn tiền #9 sau khi phát hành hóa đơn",
  status: AdjustmentStatus.ManualRequired,
  totalAmount: -30000,
  amountBeforeTax: -27273,
  taxAmount: -2727,
  lines: [],
  attempts: 5,
  lastError: "Nhà cung cấp không hỗ trợ điều chỉnh qua API",
  invoiceNo: null,
  issuedAt: null,
  manualRequiredAt: "2026-11-02T00:00:00Z",
  reminderCount: 2,
  manualResolvedAt: null,
  manualNote: null,
  createdAt: "2026-11-01T18:00:00Z",
};

describe("luật hóa đơn", () => {
  it("nút theo trạng thái: chưa phát hành → phát hành lại / sửa người mua; đã phát hành → thay thế; đã hủy → không hủy nữa", () => {
    expect(invoiceActions({ ...issued, status: InvoiceStatus.Failed })).toEqual({
      canRetry: true,
      canEditBuyer: true,
      canCancel: true,
      canReplace: false,
    });
    expect(invoiceActions(issued)).toMatchObject({ canRetry: false, canEditBuyer: false, canReplace: true });
    expect(invoiceActions({ ...issued, status: InvoiceStatus.Cancelled }).canCancel).toBe(false);
    expect(invoiceActions({ ...issued, status: InvoiceStatus.Issuing }).canCancel).toBe(false);
  });

  it("lý do cần xử lý + thao tác điều chỉnh", () => {
    expect(attentionReasons(issued)).toEqual([]);
    expect(attentionReasons({ ...issued, status: 3, adjustmentRequiredAt: "x" })).toHaveLength(2);
    expect(adjustmentActions(manualAdjustment)).toEqual({ canRetry: true, canResolve: true });
    expect(adjustmentActions({ ...manualAdjustment, status: AdjustmentStatus.Issued })).toEqual({
      canRetry: false,
      canResolve: false,
    });
  });

  it("bộ lọc URL: mặc định tab Cần xử lý, giá trị lạ bị bỏ", () => {
    const q = parseInvoiceQuery(new URLSearchParams("status=9&order=abc&page=0"));
    expect(q).toEqual({ attention: true, status: undefined, orderId: undefined, page: 1 });
    expect(invoicesHref(q, { attention: false, orderId: 9114 })).toBe("/admin/invoices?view=all&order=9114");
  });
});

describe("InvoiceDetail", () => {
  afterEach(() => vi.restoreAllMocks());

  it("hiện số, người mua, dòng thuế; ghi kết quả làm tay cho điều chỉnh", async () => {
    vi.spyOn(api, "GET").mockImplementation((async (path: string) => ({
      data:
        path === "/api/admin/sales-invoices/adjustments"
          ? [manualAdjustment]
          : path === "/api/reason-templates"
            ? []
            : issued,
      response: new Response(),
    })) as never);
    const post = vi.spyOn(api, "POST").mockResolvedValue({ data: {}, response: new Response() } as never);
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <InvoiceDetail id={7071} />
      </QueryClientProvider>,
    );
    expect(await screen.findByRole("heading", { name: "Số 0000002" })).toBeInTheDocument();
    expect(screen.getByText("FAKE-ORDER-9114")).toBeInTheDocument();
    expect(screen.getByText("1.310.900 ₫")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Phát hành lại" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Yêu cầu thay thế" })).toBeInTheDocument();

    await userEvent.type(await screen.findByLabelText("Số hóa đơn đã lập trên cổng"), " 0000099 ");
    await userEvent.click(screen.getByRole("button", { name: "Ghi đã làm tay" }));
    expect(post).toHaveBeenCalledWith("/api/admin/sales-invoices/adjustments/{id}/resolve", {
      params: { path: { id: 3 } },
      body: { invoiceNo: "0000099", note: undefined },
    });
  });
});
