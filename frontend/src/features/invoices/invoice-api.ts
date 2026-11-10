"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, complete } from "@/lib/api/client";
import { ApiError } from "@/lib/api/errors";

// Hóa đơn điện tử phía khách:
// - thông tin người mua theo đơn (khai trước khi hóa đơn được lập) và mặc định của khách (dùng cho mọi đơn chưa khai riêng);
// - hóa đơn đã phát hành của đơn (số, ký hiệu, mã tra cứu).
// Không khai gì: hóa đơn cá nhân theo tên người nhận hàng.

export const BuyerType = { Individual: 0, Company: 1 } as const;
export type BuyerTypeValue = (typeof BuyerType)[keyof typeof BuyerType];

export type InvoiceBuyer = {
  buyerType: BuyerTypeValue;
  name: string | null;
  taxCode: string | null;
  address: string | null;
  email: string | null;
};

export type IssuedInvoice = {
  orderId: number;
  buyerType: BuyerTypeValue;
  buyerName: string;
  buyerTaxCode: string | null;
  invoiceNo: string;
  series: string | null;
  lookupCode: string | null;
  issuedAt: string | null;
  totalAmount: number;
  currency: string;
  // Hóa đơn điều chỉnh (hoàn tiền / trả hàng) và thay thế đã phát hành
  adjustments?: InvoiceAdjustment[];
};

export const InvoiceAdjustmentKind = { Adjustment: 0, Replacement: 1 } as const;

export type InvoiceAdjustment = {
  kind: (typeof InvoiceAdjustmentKind)[keyof typeof InvoiceAdjustmentKind];
  invoiceNo: string;
  series: string | null;
  lookupCode: string | null;
  issuedAt: string | null;
  // Âm = điều chỉnh giảm
  totalAmount: number;
};

// 204 (chưa khai) → null
export function useOrderInvoiceInfo(orderId: number) {
  return useQuery({
    queryKey: ["orders", orderId, "invoice-info"],
    queryFn: async () =>
      complete((await api.GET("/api/Order/me/{orderId}/invoice-info", { params: { path: { orderId } } })).data ?? null) satisfies InvoiceBuyer | null,
  });
}

export function useSetOrderInvoiceInfo(orderId: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (buyer: InvoiceBuyer) =>
      complete((await api.PUT("/api/Order/me/{orderId}/invoice-info", { params: { path: { orderId } }, body: buyer })).data!) satisfies InvoiceBuyer,
    onSuccess: (saved) => queryClient.setQueryData(["orders", orderId, "invoice-info"], saved),
  });
}

// Hóa đơn chưa phát hành → backend 404 → null (không phải lỗi)
export function useIssuedInvoice(orderId: number) {
  return useQuery({
    queryKey: ["orders", orderId, "invoice"],
    queryFn: async () => {
      try {
        return (await api.GET("/api/Order/me/{orderId}/invoice", { params: { path: { orderId } } })).data! satisfies IssuedInvoice;
      } catch (error) {
        if (error instanceof ApiError && error.status === 404) return null;
        throw error;
      }
    },
  });
}

const PROFILE_KEY = ["invoice-profile"] as const;

export function useInvoiceProfile() {
  return useQuery({
    queryKey: PROFILE_KEY,
    queryFn: async () => complete((await api.GET("/api/users/me/invoice-profile")).data ?? null) satisfies InvoiceBuyer | null,
  });
}

export function useSaveInvoiceProfile() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (buyer: InvoiceBuyer | null) => {
      if (buyer === null) {
        await api.DELETE("/api/users/me/invoice-profile");
        return null;
      }
      return complete((await api.PUT("/api/users/me/invoice-profile", { body: buyer })).data!) satisfies InvoiceBuyer;
    },
    onSuccess: (saved) => queryClient.setQueryData(PROFILE_KEY, saved),
  });
}
