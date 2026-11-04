"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { PagedResult } from "@/features/catalog/types";
import { api } from "@/lib/api/client";
import type { InvoiceAdjustment, InvoiceQuery, SalesInvoice } from "./invoice-admin-rules";

// Hóa đơn điện tử (kế toán): danh sách / chi tiết, phát hành lại, sửa người mua, hủy, thay thế, điều chỉnh,
// lập tay cho đơn đã giao, chạy phát hành ngay (khi worker nền tắt).
const KEY = ["admin-invoices"] as const;

export function useAdminInvoices(query: InvoiceQuery) {
  return useQuery({
    queryKey: [...KEY, "list", query],
    placeholderData: keepPreviousData,
    queryFn: async () =>
      (
        await api.GET("/api/admin/sales-invoices", {
          params: {
            query: {
              NeedsAttention: query.attention ? true : undefined,
              Status: query.status as 0 | undefined,
              OrderId: query.orderId,
              CurrentPage: query.page,
              PageSize: 20,
            },
          },
        })
      ).data as unknown as PagedResult<SalesInvoice>,
  });
}

export function useAdminInvoice(id: number) {
  return useQuery({
    queryKey: [...KEY, "detail", id],
    queryFn: async () =>
      (await api.GET("/api/admin/sales-invoices/{id}", { params: { path: { id } } })).data as unknown as SalesInvoice,
  });
}

export function useInvoiceAdjustments(invoiceId?: number, manualOnly = false) {
  return useQuery({
    queryKey: [...KEY, "adjustments", invoiceId ?? "all", manualOnly],
    queryFn: async () =>
      (
        await api.GET("/api/admin/sales-invoices/adjustments", {
          params: { query: { invoiceId, manualOnly: manualOnly || undefined } },
        })
      ).data as unknown as InvoiceAdjustment[],
  });
}

export type BuyerInput = { buyerType: number; name?: string; taxCode?: string; address?: string; email?: string };

export type InvoiceAction =
  | { kind: "retry"; id: number }
  | { kind: "buyer"; id: number; buyer: BuyerInput }
  | { kind: "cancel"; id: number; reasonTemplateId?: number; reason?: string }
  | { kind: "replace"; id: number; reason: string; buyer?: BuyerInput }
  | { kind: "adjustmentRetry"; adjustmentId: number }
  | { kind: "adjustmentResolve"; adjustmentId: number; invoiceNo: string; note?: string }
  | { kind: "createForOrder"; orderId: number }
  | { kind: "process" };

const toBuyerBody = (buyer: BuyerInput) => ({
  buyerType: buyer.buyerType as 0,
  name: buyer.name?.trim() || undefined,
  taxCode: buyer.taxCode?.trim() || undefined,
  address: buyer.address?.trim() || undefined,
  email: buyer.email?.trim() || undefined,
});

export function useInvoiceAction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: InvoiceAction): Promise<unknown> => {
      switch (action.kind) {
        case "retry":
          return (await api.POST("/api/admin/sales-invoices/{id}/retry", { params: { path: { id: action.id } } })).data;
        case "buyer":
          return (
            await api.PUT("/api/admin/sales-invoices/{id}/buyer", {
              params: { path: { id: action.id } },
              body: toBuyerBody(action.buyer),
            })
          ).data;
        case "cancel":
          return (
            await api.POST("/api/admin/sales-invoices/{id}/cancel", {
              params: { path: { id: action.id } },
              body: { reasonTemplateId: action.reasonTemplateId, reason: action.reason?.trim() || undefined },
            })
          ).data;
        case "replace":
          return (
            await api.POST("/api/admin/sales-invoices/{id}/replace", {
              params: { path: { id: action.id } },
              body: { reason: action.reason.trim(), buyer: action.buyer ? toBuyerBody(action.buyer) : undefined },
            })
          ).data;
        case "adjustmentRetry":
          return (
            await api.POST("/api/admin/sales-invoices/adjustments/{id}/retry", {
              params: { path: { id: action.adjustmentId } },
            })
          ).data;
        case "adjustmentResolve":
          return (
            await api.POST("/api/admin/sales-invoices/adjustments/{id}/resolve", {
              params: { path: { id: action.adjustmentId } },
              body: { invoiceNo: action.invoiceNo.trim(), note: action.note?.trim() || undefined },
            })
          ).data;
        case "createForOrder":
          return (
            await api.POST("/api/admin/sales-invoices/orders/{orderId}", {
              params: { path: { orderId: action.orderId } },
            })
          ).data as unknown as SalesInvoice;
        case "process":
          return (await api.POST("/api/admin/sales-invoices/process")).data as unknown as {
            issued: number;
            adjusted: number;
          };
      }
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}

// Mẫu lý do hủy hóa đơn (ReasonPurpose.InvoiceCancel = 4)
export function useInvoiceCancelReasons() {
  return useQuery({
    queryKey: ["reason-templates", 4],
    staleTime: 10 * 60_000,
    queryFn: async () =>
      (await api.GET("/api/reason-templates", { params: { query: { purpose: 4 } } })).data as unknown as {
        reasonTemplateId: number;
        title: string;
      }[],
  });
}
