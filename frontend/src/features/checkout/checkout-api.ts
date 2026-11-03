"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { CheckoutSession } from "./types";

// Phiên checkout (backend giữ 30 phút): tạo từ các dòng đã chọn trong giỏ, mọi thay đổi (địa chỉ, cách giao,
// thanh toán, mã giảm giá, ghi chú) gửi lên backend và nhận lại phiên đã tính lại giá → frontend không tự tính tiền.

export const checkoutKey = (sessionId: string) => ["checkout", sessionId] as const;

export async function createCheckoutFromCart(): Promise<CheckoutSession> {
  return (await api.POST("/api/Checkout/myCart")).data as unknown as CheckoutSession;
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
          case "note":
            return api.PUT("/api/Checkout/{checkoutSessionId}/note", { params: { path }, body: { note: change.note } });
        }
      })();
      return result.data as unknown as CheckoutSession;
    },
    onSuccess: (session) => queryClient.setQueryData(checkoutKey(sessionId), session),
  });
}
