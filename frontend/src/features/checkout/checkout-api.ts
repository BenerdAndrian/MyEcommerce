"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { BuyNowRequest } from "./buy-now";
import type { CheckoutLoyaltyOptions, CheckoutSession } from "./types";

// Phiên checkout (backend giữ 30 phút): tạo từ các dòng đã chọn trong giỏ, mọi thay đổi (địa chỉ, cách giao,
// thanh toán, mã giảm giá, ghi chú) gửi lên backend và nhận lại phiên đã tính lại giá → frontend không tự tính tiền.

export const checkoutKey = (sessionId: string) => ["checkout", sessionId] as const;

export async function createCheckoutFromCart(): Promise<CheckoutSession> {
  return (await api.POST("/api/Checkout/myCart")).data as unknown as CheckoutSession;
}

// "Mua ngay": phiên riêng cho đúng một biến thể, không đụng tới giỏ hàng
export async function createBuyNowCheckout({ productVariantId, quantity }: BuyNowRequest): Promise<CheckoutSession> {
  return (
    await api.POST("/api/Checkout/{productVariantId}", {
      params: { path: { productVariantId } },
      body: { quantity, addOns: [] },
    })
  ).data as unknown as CheckoutSession;
}

export function useCheckoutSession(sessionId: string | null) {
  return useQuery({
    queryKey: checkoutKey(sessionId ?? "none"),
    enabled: sessionId !== null,
    // Phiên đổi theo từng thao tác của chính người dùng; không tự tải lại ngầm
    staleTime: Infinity,
    retry: false,
    queryFn: async () =>
      (
        await api.GET("/api/Checkout/{checkoutSessionId}", {
          params: { path: { checkoutSessionId: sessionId! } },
        })
      ).data as unknown as CheckoutSession,
  });
}

type CheckoutChange =
  | { kind: "address"; addressId: number }
  | { kind: "shipping"; productVariantId: number; method: number }
  | { kind: "payment"; paymentMethodId: number }
  | { kind: "applyCoupon"; couponCode: string }
  | { kind: "removeCoupon"; couponCode: string }
  | { kind: "applyVoucher"; voucherId: number }
  | { kind: "removeVoucher"; voucherId: number }
  | { kind: "loyalty"; points: number }
  | { kind: "insurance"; enabled: boolean }
  | { kind: "note"; note: string };

// Một mutation cho mọi thay đổi trên phiên: backend trả phiên mới → ghi thẳng vào cache
export function useCheckoutChange(sessionId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (change: CheckoutChange): Promise<CheckoutSession> => {
      const path = { checkoutSessionId: sessionId };
      const result = await (() => {
        switch (change.kind) {
          case "address":
            return api.PUT("/api/Checkout/{checkoutSessionId}/address/{userAddressId}", {
              params: { path: { ...path, userAddressId: change.addressId } },
            });
          case "shipping":
            return api.PUT("/api/Checkout/{checkoutSessionId}/shipping-method", {
              params: { path },
              body: { productVariantId: change.productVariantId, method: change.method as 0 },
            });
          case "payment":
            return api.PUT("/api/Checkout/{checkoutSessionId}/payment-method/{paymentMethodId}", {
              params: { path: { ...path, paymentMethodId: change.paymentMethodId } },
            });
          case "applyCoupon":
            return api.POST("/api/Checkout/{checkoutSessionId}/promotions", {
              params: { path },
              body: { couponCode: change.couponCode },
            });
          case "removeCoupon":
            return api.DELETE("/api/Checkout/{checkoutSessionId}/promotions", {
              params: { path },
              body: { couponCode: change.couponCode },
            });
          case "applyVoucher":
            return api.POST("/api/Checkout/{checkoutSessionId}/promotions", {
              params: { path },
              body: { voucherId: change.voucherId },
            });
          case "removeVoucher":
            return api.DELETE("/api/Checkout/{checkoutSessionId}/promotions", {
              params: { path },
              body: { voucherId: change.voucherId },
            });
          case "loyalty":
            return api.PUT("/api/Checkout/{checkoutSessionId}/loyalty-points", { params: { path }, body: { points: change.points } });
          case "insurance":
            return api.PUT("/api/Checkout/{checkoutSessionId}/shipping-insurance", {
              params: { path },
              body: { enabled: change.enabled },
            });
          case "note":
            return api.PUT("/api/Checkout/{checkoutSessionId}/note", { params: { path }, body: { note: change.note } });
        }
      })();
      return result.data as unknown as CheckoutSession;
    },
    onSuccess: (session, change) => {
      queryClient.setQueryData(checkoutKey(sessionId), session);
      // Lựa chọn dùng điểm phụ thuộc tổng tiền → đọc lại sau mỗi thay đổi
      if (change.kind !== "note") {
        queryClient.invalidateQueries({ queryKey: [...checkoutKey(sessionId), "loyalty"] });
        // Tiết kiệm của từng voucher / voucher đang áp đổi theo phiên
        queryClient.invalidateQueries({ queryKey: [...checkoutKey(sessionId), "vouchers"] });
      }
    },
  });
}

export function useCheckoutLoyalty(sessionId: string) {
  return useQuery({
    queryKey: [...checkoutKey(sessionId), "loyalty"],
    queryFn: async () =>
      (await api.GET("/api/Checkout/{checkoutSessionId}/loyalty-points", { params: { path: { checkoutSessionId: sessionId } } }))
        .data as unknown as CheckoutLoyaltyOptions,
  });
}

// GET /api/Checkout/{id}/voucher-options: voucher trong ví cho phiên này — đang áp / áp được + tiết kiệm / lý do, gợi ý tốt nhất
export type CheckoutVoucherOption = {
  voucherId: number;
  userVoucherId: number;
  voucherName: string;
  description: string | null;
  expiresAt: string | null;
  isApplied: boolean;
  canApply: boolean;
  reason: string | null;
  estimatedSaving: number;
  isBest: boolean;
};

export function useVoucherOptions(sessionId: string) {
  return useQuery({
    queryKey: [...checkoutKey(sessionId), "vouchers"],
    queryFn: async () =>
      ((
        await api.GET("/api/Checkout/{checkoutSessionId}/voucher-options", {
          params: { path: { checkoutSessionId: sessionId } },
        })
      ).data ?? []) as unknown as CheckoutVoucherOption[],
  });
}
