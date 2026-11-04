"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { PagedResult } from "@/features/catalog/types";
import type { CancelRequest, OrderDetail, OrderSummary } from "@/features/orders/orders-api";
import { api } from "@/lib/api/client";
import type { AdminOrderQuery } from "./admin-order-filters";

// Đơn hàng phía quản trị (Admin). Kiểu đơn dùng chung với trang của khách (features/orders), thêm vài trường chỉ Admin cần.

export type AdminOrderSummary = OrderSummary & { salesChannel: 0 | 1; storeId: number | null };
export type AdminOrderDetail = OrderDetail & { userId: number; salesChannel: 0 | 1 };
export type AdminCancelRequest = CancelRequest & { userID: number; rejectedAt: string | null };

export type OrderAuditEntry = {
  id: number;
  field: string;
  before: string | null;
  after: string | null;
  actorUserId: number | null;
  actorName: string | null;
  reason: string | null;
  createdAt: string;
};

const ADMIN_ORDERS_KEY = ["admin-orders"] as const;
const CANCEL_REQUESTS_KEY = ["admin-cancel-requests"] as const;
// ReasonPurpose.CancelRequestReject của backend
const CANCEL_REJECT_PURPOSE = 1;

export function useAdminOrders(query: AdminOrderQuery) {
  return useQuery({
    queryKey: [...ADMIN_ORDERS_KEY, "list", query],
    queryFn: async () =>
      (
        await api.GET("/api/Order", {
          params: {
            query: {
              Search: query.search || undefined,
              Status: query.status,
              PaymentStatus: query.paymentStatus,
              // Ngày lọc theo giờ trình duyệt → gửi mốc UTC (đầu ngày from, hết ngày to)
              From: query.from ? new Date(`${query.from}T00:00:00`).toISOString() : undefined,
              To: query.to ? new Date(`${query.to}T23:59:59.999`).toISOString() : undefined,
              CurrentPage: query.page,
              PageSize: 20,
            },
          },
        })
      ).data as unknown as PagedResult<AdminOrderSummary>,
    placeholderData: keepPreviousData,
  });
}

export function useAdminOrder(orderId: number, options?: { enabled?: boolean }) {
  return useQuery({
    queryKey: [...ADMIN_ORDERS_KEY, "detail", orderId],
    enabled: options?.enabled ?? true,
    queryFn: async () =>
      (await api.GET("/api/admin/orders/{orderId}", { params: { path: { orderId } } }))
        .data as unknown as AdminOrderDetail,
  });
}

// Lịch sử thay đổi của đơn (ai, khi nào, trước / sau, lý do)
export function useOrderAudit(orderId: number) {
  return useQuery({
    queryKey: [...ADMIN_ORDERS_KEY, "audit", orderId],
    queryFn: async () =>
      ((await api.GET("/api/orders/{orderId}/audit", { params: { path: { orderId } } })).data ??
        []) as unknown as OrderAuditEntry[],
  });
}

// Admin xác nhận đơn đang chờ: đơn sang kho đóng gói
export function useConfirmOrder() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (orderId: number) => {
      await api.POST("/api/Order/{orderId}/Confirmed", { params: { path: { orderId } } });
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ADMIN_ORDERS_KEY }),
  });
}

export function useCancelRequests() {
  return useQuery({
    queryKey: CANCEL_REQUESTS_KEY,
    queryFn: async () => {
      const rows = ((await api.GET("/api/CancelRequest")).data ?? []) as unknown as AdminCancelRequest[];
      return [...rows].sort((a, b) => b.requestedAt.localeCompare(a.requestedAt));
    },
  });
}

export function useCancelRejectReasons() {
  return useQuery({
    queryKey: ["reason-templates", CANCEL_REJECT_PURPOSE],
    queryFn: async () =>
      (await api.GET("/api/reason-templates", { params: { query: { purpose: CANCEL_REJECT_PURPOSE } } }))
        .data as unknown as { reasonTemplateId: number; title: string }[],
  });
}

export type VoidResult = {
  success: boolean;
  results: { shipmentId: number; success: boolean; errorMessage: string | null }[];
};

export type CancelRequestAction =
  | { kind: "approve"; requestId: number }
  | { kind: "decline"; requestId: number; reasonTemplateId: number | null; reason: string | null }
  | { kind: "voidShipping"; requestId: number };

export function useCancelRequestAction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: CancelRequestAction): Promise<VoidResult | void> => {
      const path = { CancelRequestId: action.requestId };
      switch (action.kind) {
        case "approve":
          await api.POST("/api/CancelRequest/{CancelRequestId}/Approve", { params: { path } });
          return;
        case "decline":
          await api.POST("/api/CancelRequest/{CancelRequestId}/decline", {
            params: { path },
            body: { reasonTemplateId: action.reasonTemplateId, reason: action.reason },
          });
          return;
        case "voidShipping":
          // Gọi hãng vận chuyển hủy vận đơn đã mua (thao tác thật với hãng)
          return (await api.POST("/api/CancelRequest/{CancelRequestId}/void-shipping", { params: { path } }))
            .data as unknown as VoidResult;
      }
    },
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: CANCEL_REQUESTS_KEY }),
        queryClient.invalidateQueries({ queryKey: ADMIN_ORDERS_KEY }),
      ]),
  });
}
