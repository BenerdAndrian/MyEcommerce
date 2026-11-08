"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { PagedResult } from "@/features/catalog/types";
import type { AfterSaleDetail, AfterSaleLogistics, AfterSaleSummary } from "@/features/after-sales/after-sales-api";
import type { RequestStatusValue } from "@/features/after-sales/after-sale-rules";
import { ADMIN_REFUNDS_KEY } from "@/features/refunds-admin/refunds-api";
import type { Schemas } from "@/lib/api/client";
import { api } from "@/lib/api/client";

// Đổi / trả phía quản trị (Admin; kho dùng được phần nhận hàng / kiểm hàng / vận đơn). Endpoint trả IActionResult →
// kiểu khai báo theo DTO backend; phần chung với khách lấy từ features/after-sales.

// AfterSaleAddressSnapshotDto (địa chỉ lấy hàng trả / nhận hàng đổi, chụp lúc gửi yêu cầu)
export type AfterSaleAddress = {
  receiverName: string;
  phoneNumber: string;
  addressDetail: string;
  wardName: string;
  provinceName: string;
} | null;
type Address = AfterSaleAddress;

export type AdminAfterSaleDetail = AfterSaleDetail & {
  inspectionReason: number;
  afterSaleExchangeItems: { addOns: { name: string }[] } | null;
  pickUpAddress: Address;
  deliveryAddress: Address;
};

// Logistics đầy đủ (khách chỉ dùng một phần): kho nhận, hạn bàn giao, khoản thu, chênh lệch phí ship
export type AdminAfterSaleLogistics = Omit<AfterSaleLogistics, "shipments"> & {
  orderId: number;
  receivingWarehouseId: number | null;
  handoverOverdueAt: string | null;
  restockedAt: string | null;
  isPriceGapProcessed: boolean;
  sendBackShippingAmount: number | null;
  returnShippingDifferenceAmount: number | null;
  replacementShippingAmount: number | null;
  exchangeChargeAmount: number | null;
  shippingQuoteIsFinal: boolean;
  shippingVariances: {
    id: number;
    kind: number;
    shipmentId: number | null;
    chargedAmount: number;
    actualAmount: number;
    variance: number;
    reason: string | null;
    createdAt: string;
  }[];
  shipments: {
    shipmentId: number;
    orderId: number;
    warehouseId: number;
    purpose: number;
    status: number;
    labelPurchaseStatus: number;
    providerCode: string | null;
    carrier: string | null;
    trackingCode: string | null;
    labelUrl: string | null;
    parcelCount: number;
  }[];
};

export type AddOnRefundOption = {
  orderItemAddOnId: number;
  name: string;
  choiceLabel: string | null;
  text: string | null;
  isRefundable: boolean;
  paidAmount: number;
  refundedAmount: number;
  maxRefundable: number;
  notAllowedReason: string | null;
};

export type AdminAfterSaleQuery = {
  statuses: readonly RequestStatusValue[];
  type?: 0 | 1;
  search?: string;
  page: number;
};

const KEY = ["admin-after-sales"] as const;
const detailKey = (id: number) => [...KEY, "detail", id] as const;
// ReasonPurpose của backend
export const REASON_PURPOSE = { AfterSaleReject: 2, AddOnRefund: 8 } as const;

export function useAdminAfterSales(query: AdminAfterSaleQuery) {
  return useQuery({
    queryKey: [...KEY, "list", query],
    queryFn: async () =>
      (
        await api.GET("/api/after-sales", {
          params: {
            query: {
              Statuses: query.statuses.length
                ? (query.statuses as unknown as Schemas["AfterSaleRequestStatus"][])
                : undefined,
              AfterSaleType: query.type as Schemas["AfterSaleType"] | undefined,
              Search: query.search || undefined,
              CurrentPage: query.page,
              PageSize: 20,
            },
          },
        })
      ).data as unknown as PagedResult<AfterSaleSummary>,
    placeholderData: keepPreviousData,
  });
}

export function useAdminAfterSale(id: number) {
  return useQuery({
    queryKey: detailKey(id),
    queryFn: async () =>
      (await api.GET("/api/after-sales/{afterSalesId}", { params: { path: { afterSalesId: id } } }))
        .data as unknown as AdminAfterSaleDetail,
  });
}

export function useAdminAfterSaleLogistics(id: number) {
  return useQuery({
    queryKey: [...detailKey(id), "logistics"],
    queryFn: async () =>
      (await api.GET("/api/after-sales/{afterSalesId}/logistics", { params: { path: { afterSalesId: id } } }))
        .data as unknown as AdminAfterSaleLogistics,
  });
}

export function useAddOnRefundOptions(id: number) {
  return useQuery({
    queryKey: [...detailKey(id), "addon-refunds"],
    queryFn: async () =>
      ((await api.GET("/api/after-sales/{afterSaleId}/addon-refunds", { params: { path: { afterSaleId: id } } }))
        .data ?? []) as unknown as AddOnRefundOption[],
  });
}

export function useReasonTemplates(purpose: number) {
  return useQuery({
    queryKey: ["reason-templates", purpose],
    queryFn: async () =>
      (await api.GET("/api/reason-templates", { params: { query: { purpose: purpose as Schemas["ReasonPurpose"] } } }))
        .data as unknown as {
        reasonTemplateId: number;
        title: string;
      }[],
  });
}

// Mọi thao tác của Admin / kho trên một yêu cầu. Thao tác gọi hãng thật: hủy nhãn; báo phí gửi trả (lấy giá ở hãng).
export type AdminAfterSaleAction =
  | { kind: "approve" }
  | { kind: "reject"; reasonTemplateId: number | null; note: string | null }
  | { kind: "returnShipment" }
  | { kind: "extendHandover"; extraDays: number; note: string }
  | { kind: "confirmHandover"; handedOverAt: string; note: string }
  | { kind: "receive"; note: string | null }
  | { kind: "closeNotReturned"; note: string }
  | { kind: "inspectApprove"; note: string | null }
  | { kind: "inspectReject"; reason: number; note: string | null }
  | { kind: "replacement" }
  | { kind: "quoteSendBack" }
  | { kind: "sendBack" }
  | { kind: "voidLabel"; shipmentId: number }
  | { kind: "approveVariance"; shipmentId: number; maxLabelCost: number; reason: string | null }
  | { kind: "refundObligation" }
  | {
      kind: "addOnRefunds";
      items: { orderItemAddOnId: number; amount: number | null }[];
      reasonTemplateId: number | null;
      reason: string | null;
    };

export function useAdminAfterSaleAction(id: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: AdminAfterSaleAction) => {
      const path = { afterSalesId: id };
      switch (action.kind) {
        case "approve":
          return void (await api.PUT("/api/after-sales/{afterSalesId}/approve", { params: { path } }));
        case "reject":
          return void (await api.PUT("/api/after-sales/{afterSalesId}/reject", {
            params: { path },
            body: { reasonTemplateId: action.reasonTemplateId, note: action.note },
          }));
        case "returnShipment":
          return void (await api.POST("/api/after-sales/{afterSalesId}/return-shipment", { params: { path } }));
        case "extendHandover":
          return void (await api.POST("/api/after-sales/{afterSalesId}/handover/extend", {
            params: { path },
            body: { extraDays: action.extraDays, note: action.note },
          }));
        case "confirmHandover":
          return void (await api.POST("/api/after-sales/{afterSalesId}/handover/confirm", {
            params: { path },
            body: { handedOverAt: action.handedOverAt, note: action.note },
          }));
        case "receive":
          return void (await api.POST("/api/after-sales/{afterSalesId}/return/receive", {
            params: { path },
            body: { note: action.note },
          }));
        case "closeNotReturned":
          return void (await api.POST("/api/after-sales/{afterSalesId}/close-not-returned", {
            params: { path },
            body: { note: action.note },
          }));
        case "inspectApprove":
          return void (await api.POST("/api/after-sales/{afterSalesId}/inspection/approve", {
            params: { path },
            body: { note: action.note },
          }));
        case "inspectReject":
          return void (await api.POST("/api/after-sales/{afterSalesId}/inspection/reject", {
            params: { path },
            body: { reason: action.reason as Schemas["InspectionReason"], note: action.note },
          }));
        case "replacement":
          return void (await api.POST("/api/after-sales/{afterSalesId}/replacement-shipments", { params: { path } }));
        case "quoteSendBack":
          return void (await api.POST("/api/after-sales/{afterSalesId}/send-back/quote", { params: { path } }));
        case "sendBack":
          return void (await api.POST("/api/after-sales/{afterSalesId}/send-back-shipment", { params: { path } }));
        case "voidLabel":
          return void (await api.POST("/api/after-sales/{afterSalesId}/shipments/{shipmentId}/void-label", {
            params: { path: { ...path, shipmentId: action.shipmentId } },
          }));
        case "approveVariance":
          return void (await api.POST(
            "/api/after-sales/{afterSalesId}/shipments/{shipmentId}/shipping-variance/approve",
            {
              params: { path: { ...path, shipmentId: action.shipmentId } },
              body: { maxLabelCost: action.maxLabelCost, reason: action.reason },
            },
          ));
        case "refundObligation":
          return void (await api.POST("/api/after-sales/{afterSalesId}/refund-obligation", { params: { path } }));
        case "addOnRefunds":
          return void (await api.POST("/api/after-sales/{afterSaleId}/addon-refunds", {
            params: { path: { afterSaleId: id } },
            body: { items: action.items, reasonTemplateId: action.reasonTemplateId, reason: action.reason },
          }));
      }
    },
    // Kiểm hàng đạt / ghi bù / hoàn add-on tạo khoản hoàn ở backend → làm mới cả danh sách hoàn tiền,
    // nếu không trang vẫn báo "chưa có khoản hoàn" và mời ghi bù
    onSettled: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: KEY }),
        queryClient.invalidateQueries({ queryKey: ADMIN_REFUNDS_KEY }),
      ]),
  });
}
