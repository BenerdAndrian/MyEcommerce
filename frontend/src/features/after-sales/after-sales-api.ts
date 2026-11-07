"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import { postForm } from "@/lib/api/form";
import type { PagedResult } from "@/features/catalog/types";
import type { PaymentStatusValue } from "@/features/orders/payment-status";
import type {
  AfterSaleTypeValue,
  InspectionStatusValue,
  RequestStatusValue,
  ReturnMethodValue,
} from "./after-sale-rules";

// Yêu cầu đổi / trả của khách (api/after-sales). Endpoint trả IActionResult → kiểu khai báo ở đây theo DTO backend.

export type AfterSaleSummary = {
  afterSaleId: number;
  afterSaleRequestStatus: RequestStatusValue;
  resolutionNote: string | null;
  orderId: number;
  afterSaleType: AfterSaleTypeValue;
  returnReason: number | null;
  exchangeReason: number | null;
  requestedAt: string;
  returnMethod: ReturnMethodValue;
};

export type AfterSaleDetail = AfterSaleSummary & {
  inspectedAt: string | null;
  note: string | null;
  afterSaleItems: {
    orderItemId: number;
    productVariantId: number;
    returnQuantity: number;
    // Tên + SKU hàng trả (backend gửi kèm: nhân viên kho không đọc được đơn của Admin)
    productName?: string | null;
    sku?: string | null;
  } | null;
  afterSaleExchangeItems: {
    productVariantId: number;
    exchangeQuantity: number;
    productName: string | null;
    sku: string | null;
  } | null;
  inspectionStatus: InspectionStatusValue;
  inspectionNote: string | null;
  // Ảnh minh chứng khách gửi kèm yêu cầu
  imageUrls: string[];
};

export type AfterSaleLogistics = {
  afterSaleId: number;
  returnHandoverDeadline: string | null;
  returnHandedOverAt: string | null;
  returnReceivedAt: string | null;
  priceGapAmount: number | null;
  completedAt: string | null;
  returnMethod: ReturnMethodValue;
  customerPaysReturnShipping: boolean;
  returnShippingQuote: number | null;
  selfShipCarrier: string | null;
  selfShipTrackingCode: string | null;
  shipments: {
    shipmentId: number;
    purpose: number;
    status: number;
    carrier: string | null;
    trackingCode: string | null;
  }[];
  payments: { paymentId: number; purpose: number; amount: number; status: PaymentStatusValue; paidAt: string | null }[];
  // Thành phần của từng khoản thanh toán (khoản gộp đổi hàng = chênh lệch giá + phí gửi hàng đổi)
  chargeLines: { id: number; paymentId: number; kind: number; amount: number }[];
};

const KEY = ["after-sales"] as const;

export function useMyAfterSales(page: number) {
  return useQuery({
    queryKey: [...KEY, "my", page],
    queryFn: async () =>
      (await api.GET("/api/after-sales/my", { params: { query: { CurrentPage: page, PageSize: 10 } } }))
        .data as unknown as PagedResult<AfterSaleSummary>,
  });
}

export function useAfterSale(id: number) {
  return useQuery({
    queryKey: [...KEY, id],
    queryFn: async () =>
      (await api.GET("/api/after-sales/{afterSalesId}", { params: { path: { afterSalesId: id } } }))
        .data as unknown as AfterSaleDetail,
  });
}

export function useAfterSaleLogistics(id: number) {
  return useQuery({
    queryKey: [...KEY, id, "logistics"],
    queryFn: async () =>
      (await api.GET("/api/after-sales/{afterSalesId}/logistics", { params: { path: { afterSalesId: id } } }))
        .data as unknown as AfterSaleLogistics,
  });
}

export type NewAfterSale = {
  type: AfterSaleTypeValue;
  orderId: number;
  orderItemId: number;
  productVariantId: number;
  quantity: number;
  reason: number;
  note: string;
  images: File[];
  returnMethod: ReturnMethodValue;
  pickUpAddressId: number | null;
  // Đổi hàng
  exchangeVariantId: number | null;
  deliveryAddressId: number | null;
  // Trả hàng lý do phía khách: đồng ý trả trước phần phí gửi trả vượt tiền hoàn
  payShippingDifference: boolean;
};

// Tên trường theo ReturnRequestModel / ExchangeRequestModel của backend (model binding [FromForm])
export function afterSaleFormData(input: NewAfterSale): FormData {
  const form = new FormData();
  const set = (name: string, value: string | number | null | undefined) => {
    if (value !== null && value !== undefined && value !== "") form.append(name, String(value));
  };
  if (input.type === 0) {
    set("OrderId", input.orderId);
    set("OrderItemId", input.orderItemId);
    set("ProductVariantId", input.productVariantId);
    set("Quantity", input.quantity);
    set("PayShippingDifference", input.payShippingDifference ? "true" : "false");
  } else {
    set("ProductExchangeFrom.OrderId", input.orderId);
    set("ProductExchangeFrom.ProductVariantId", input.productVariantId);
    set("ProductExchangeFrom.Quantity", input.quantity);
    set("ProductExchangeTo.ProductVariantId", input.exchangeVariantId);
    set("ProductExchangeTo.Quantity", input.quantity);
    set("DeliveryAddressId", input.deliveryAddressId);
  }
  set("Reason", input.reason);
  set("Note", input.note.trim());
  set("ReturnMethod", input.returnMethod);
  set("PickUpAddressId", input.pickUpAddressId);
  for (const file of input.images) form.append("ImageFiles", file);
  return form;
}

export function useCreateAfterSale() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: NewAfterSale) =>
      postForm<AfterSaleDetail>(
        input.type === 0 ? "/api/after-sales/returns" : "/api/after-sales/exchanges",
        afterSaleFormData(input),
      ),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}

// Hủy (chỉ khi chờ duyệt), khai mã vận đơn tự gửi, mở link thanh toán khoản thu
export function useAfterSaleAction(id: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (
      action: { kind: "cancel" } | { kind: "self-ship"; carrier: string; trackingCode: string } | { kind: "pay" },
    ) => {
      const path = { afterSalesId: id };
      if (action.kind === "cancel") {
        await api.PUT("/api/after-sales/{afterSalesId}/cancel", { params: { path } });
      } else if (action.kind === "self-ship") {
        await api.PUT("/api/after-sales/{afterSalesId}/self-ship", {
          params: { path },
          body: { carrier: action.carrier, trackingCode: action.trackingCode },
        });
      } else {
        const result = (await api.POST("/api/after-sales/{afterSalesId}/payment-url", { params: { path } }))
          .data as unknown as { paymentUrl: string };
        window.location.assign(result.paymentUrl);
      }
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: [...KEY, id] }),
  });
}
