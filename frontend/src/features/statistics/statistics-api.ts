"use client";

import { useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { DateRange } from "./statistics-rules";

// Thống kê cho Admin (chỉ đọc, api/admin/statistics/*). Kiểu khớp DTO backend (StatisticsDtos.cs).

export type StatisticsOverview = {
  from: string;
  to: string;
  currency: string;
  orders: number;
  ordersByStatus: Record<string, number>;
  cancelledOrders: number;
  paidOrders: number;
  grossRevenue: number;
  afterSaleRevenue: number;
  refunds: number;
  netRevenue: number;
  averageOrderValue: number;
  shippingFeesCollected: number;
  discountsGiven: number;
  newCustomers: number;
  buyingCustomers: number;
};

export type SalesPoint = {
  periodStart: string;
  orders: number;
  cancelledOrders: number;
  paidOrders: number;
  grossRevenue: number;
  afterSaleRevenue: number;
  refunds: number;
  netRevenue: number;
};

export type SalesSeries = { from: string; to: string; groupBy: string; currency: string; points: SalesPoint[] };

export type TopProduct = {
  productVariantId: number;
  productId: number;
  productName: string;
  sku: string;
  quantitySold: number;
  quantityReturned: number;
  revenue: number;
};

export type ProfitReport = {
  netRevenue: number;
  costOfGoodsSold: number;
  grossProfit: number;
  grossMarginPercent: number | null;
  unitsSold: number;
  unitsSoldWithoutCost: number;
  inventoryValue: number;
  unitsInStockWithoutCost: number;
};

export type LowStockRow = {
  warehouseId: number;
  warehouseName: string;
  productVariantId: number;
  sku: string;
  productName: string;
  onHand: number;
  reserved: number;
  available: number;
  minQuantity: number;
  incomingQuantity: number;
};

const KEY = ["statistics"] as const;

export function useOverview(range: DateRange) {
  return useQuery({
    queryKey: [...KEY, "overview", range],
    queryFn: async () =>
      (await api.GET("/api/admin/statistics/overview", { params: { query: { From: range.from, To: range.to } } }))
        .data as unknown as StatisticsOverview,
  });
}

export function useSales(range: DateRange, groupBy: string) {
  return useQuery({
    queryKey: [...KEY, "sales", range, groupBy],
    queryFn: async () =>
      (
        await api.GET("/api/admin/statistics/sales", {
          params: { query: { From: range.from, To: range.to, GroupBy: groupBy } },
        })
      ).data as unknown as SalesSeries,
  });
}

export function useTopProducts(range: DateRange) {
  return useQuery({
    queryKey: [...KEY, "top", range],
    queryFn: async () =>
      (
        await api.GET("/api/admin/statistics/top-products", {
          params: { query: { From: range.from, To: range.to, SortBy: "revenue", Limit: 8 } },
        })
      ).data as unknown as TopProduct[],
  });
}

export function useProfit(range: DateRange) {
  return useQuery({
    queryKey: [...KEY, "profit", range],
    queryFn: async () =>
      (await api.GET("/api/admin/statistics/profit", { params: { query: { From: range.from, To: range.to } } }))
        .data as unknown as ProfitReport,
  });
}

export function useLowStock() {
  return useQuery({
    queryKey: [...KEY, "low-stock"],
    queryFn: async () =>
      (await api.GET("/api/admin/statistics/low-stock", { params: { query: { Limit: 8 } } }))
        .data as unknown as LowStockRow[],
  });
}
