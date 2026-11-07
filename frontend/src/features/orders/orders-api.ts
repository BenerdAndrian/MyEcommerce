"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import { TRACKING_REFRESH_MS, trackingIsLive, type OrderStatusValue } from "./order-status";
import type { PaymentStatusValue } from "./payment-status";

// Kiểu dùng tại giao diện đơn hàng; GET chi tiết có hợp đồng OrderDetailDto trong OpenAPI.

export type OrderItem = {
  orderItemID: number;
  productId: number;
  productVariantID: number;
  productName: string;
  sku: string;
  quantity: number;
  unitPrice: number;
  totalPrice: number;
  imageUrl: string | null;
  isGift: boolean;
  optionValues: { productOptionName: string; value: string }[] | null;
};

export type OrderSummary = {
  orderID: number;
  orderFulfillmentStatus: OrderStatusValue;
  paymentState: PaymentStatusValue;
  subTotal: number;
  shippingFee: number;
  discountAmount: number;
  loyaltyDiscountAmount: number;
  // Phí thu hộ (COD) khách trả, đã cộng trong totalAmount
  codFeeAmount?: number;
  addOnAmount: number;
  totalAmount: number;
  currency: string;
  receiverName: string;
  receiverPhone: string;
  shippingAddress: string;
  customerNote: string | null;
  createdAt: string;
  paymentExpiresAt: string | null;
  deliveredAt: string | null;
  orderItems: OrderItem[];
};

export type OrderDetail = OrderSummary & {
  payment: {
    paymentMethodName: string;
    paymentMethodCode?: string | null;
    isOnline: boolean;
    status: PaymentStatusValue;
    amount: number;
    paidAt: string | null;
  } | null;
  shipments: {
    shipmentId: number;
    warehouseName: string | null;
    shippingMethodName: string | null;
    carrier: string | null;
    trackingCode: string | null;
    parcelCount: number;
  }[];
};

export type TrackingEvent = {
  id: number;
  status: number;
  description: string | null;
  occuredAt: string;
  trackingCode: string | null;
};

export type CancelRequest = {
  cancellationRequestId: number;
  orderId: number;
  reason: number;
  content: string | null;
  cancellationRequestState: 0 | 1 | 2 | 3 | 4;
  requestedAt: string;
  rejectReason: string | null;
};

export const ordersKey = ["orders"] as const;

export function useMyOrders() {
  return useQuery({
    queryKey: ordersKey,
    queryFn: async () => {
      const orders = ((await api.GET("/api/Order/me")).data ?? []) as unknown as OrderSummary[];
      return [...orders].sort((a, b) => b.createdAt.localeCompare(a.createdAt));
    },
  });
}

export function useMyOrder(orderId: number, options?: { enabled?: boolean }) {
  return useQuery({
    queryKey: [...ordersKey, orderId],
    enabled: options?.enabled ?? true,
    queryFn: async () =>
      (await api.GET("/api/Order/me/{orderId}", { params: { path: { orderId } } })).data as unknown as OrderDetail,
  });
}

export function useOrderTracking(orderId: number, enabled: boolean) {
  return useQuery({
    queryKey: [...ordersKey, orderId, "tracking"],
    enabled,
    // Hỏi lại mỗi 60 s tới khi kiện tới trạng thái cuối (trackingIsLive)
    refetchInterval: (query) => (enabled && trackingIsLive(query.state.data) ? TRACKING_REFRESH_MS : false),
    queryFn: async () => {
      const events = ((
        await api.GET("/api/Shipment/ShipmentTrackingEvents/{orderID}", { params: { path: { orderID: orderId } } })
      ).data ?? []) as unknown as TrackingEvent[];
      return [...events].sort((a, b) => b.occuredAt.localeCompare(a.occuredAt));
    },
  });
}

export function useMyCancelRequests() {
  return useQuery({
    queryKey: ["cancel-requests", "me"],
    queryFn: async () => ((await api.GET("/api/CancelRequest/me")).data ?? []) as unknown as CancelRequest[],
  });
}

// Hành động trên đơn: xong thì tải lại đơn + danh sách + yêu cầu hủy
export function useOrderAction(orderId: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (
      action:
        | { kind: "cancelNow" }
        | { kind: "requestCancel"; reason: number; content?: string }
        | { kind: "confirmReceived" }
        | { kind: "retryPayment" },
    ): Promise<string | null> => {
      const path = { orderId };
      switch (action.kind) {
        case "cancelNow":
          await api.DELETE("/api/Order/{orderId}", { params: { path } });
          return null;
        case "requestCancel":
          await api.POST("/api/CancelRequest/{orderId}/request", {
            params: { path },
            body: { reason: action.reason as 0, content: action.content || null },
          });
          return null;
        case "confirmReceived":
          await api.POST("/api/Order/{orderId}/confirm-received", { params: { path } });
          return null;
        case "retryPayment": {
          const result = (await api.POST("/api/payments/vnpay/{orderId}/payment-url", { params: { path } }))
            .data as unknown as { paymentUrl: string };
          return result.paymentUrl;
        }
      }
    },
    onSuccess: (paymentUrl) => {
      if (paymentUrl) {
        window.location.assign(paymentUrl);
        return;
      }
      queryClient.invalidateQueries({ queryKey: ordersKey });
      queryClient.invalidateQueries({ queryKey: ["cancel-requests"] });
    },
  });
}
