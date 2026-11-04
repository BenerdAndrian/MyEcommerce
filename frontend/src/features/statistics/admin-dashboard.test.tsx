import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { api } from "@/lib/api/client";
import { AdminDashboard } from "./admin-dashboard";

const session = vi.hoisted(() => ({ roles: ["Admin"] }));
vi.mock("@/features/auth/session-context", () => ({
  useSession: () => ({ user: { id: 1, userName: "admin", roles: session.roles }, isLoading: false }),
}));

// Dữ liệu đúng dạng backend trả (lấy từ API dev 2026-11-05)
const responses: Record<string, unknown> = {
  "/api/admin/statistics/overview": {
    from: "2026-10-07",
    to: "2026-11-05",
    currency: "VND",
    orders: 132,
    ordersByStatus: { Confirmed: 1, Delivered: 73, Completed: 8, Cancelled: 48, Returned: 2 },
    cancelledOrders: 48,
    paidOrders: 121,
    grossRevenue: 36192450,
    afterSaleRevenue: 1186450,
    refunds: 4485800,
    netRevenue: 32893100,
    averageOrderValue: 299111,
    shippingFeesCollected: 1766450,
    discountsGiven: 143500,
    newCustomers: 3,
    buyingCustomers: 4,
  },
  "/api/admin/statistics/sales": {
    from: "2026-10-07",
    to: "2026-11-05",
    groupBy: "day",
    currency: "VND",
    points: [
      {
        periodStart: "2026-10-29",
        orders: 25,
        cancelledOrders: 17,
        paidOrders: 18,
        grossRevenue: 1801800,
        afterSaleRevenue: 0,
        refunds: 1121800,
        netRevenue: 680000,
      },
    ],
  },
  "/api/admin/statistics/top-products": [
    {
      productVariantId: 13,
      productId: 11,
      productName: "E2E Tai nghe Bluetooth Aria",
      sku: "E2E-ARIA-BLK",
      quantitySold: 11,
      quantityReturned: 4,
      revenue: 14190000,
    },
  ],
  "/api/admin/statistics/profit": {
    netRevenue: 32893100,
    costOfGoodsSold: 1357000,
    grossProfit: 31536100,
    grossMarginPercent: 95.87,
    unitsSold: 398,
    unitsSoldWithoutCost: 18,
    inventoryValue: 70771018,
    unitsInStockWithoutCost: 399,
  },
  "/api/admin/statistics/low-stock": [
    {
      warehouseId: 1,
      warehouseName: "Kho Hồ Chí Minh",
      productVariantId: 12,
      sku: "DEV-WARDROBE",
      productName: "Tủ quần áo",
      onHand: 2,
      reserved: 0,
      available: 2,
      minQuantity: 5,
      incomingQuantity: 0,
    },
  ],
};

function mount() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <AdminDashboard />
    </QueryClientProvider>,
  );
}

afterEach(() => vi.restoreAllMocks());

describe("AdminDashboard", () => {
  it("Admin thấy chỉ số, biểu đồ, bán chạy, sắp hết hàng từ dữ liệu thật", async () => {
    session.roles = ["Admin"];
    vi.spyOn(api, "GET").mockImplementation((async (path: string) => ({
      data: responses[path],
      response: new Response(),
    })) as never);
    mount();
    expect(await screen.findByText("32.893.100 ₫")).toBeInTheDocument();
    expect(screen.getByText("121 đã trả")).toBeInTheDocument();
    expect(screen.getByText((_, el) => el?.tagName === "LI" && el.textContent === "Đã giao: 73")).toBeInTheDocument();
    expect(await screen.findByText("E2E Tai nghe Bluetooth Aria")).toBeInTheDocument();
    expect(screen.getByText("Tủ quần áo")).toBeInTheDocument();
    expect(await screen.findByText(/18 sp chưa có giá vốn/)).toBeInTheDocument();
  });

  it("nhân viên kho không gọi API thống kê, thấy việc cần làm của kho", async () => {
    session.roles = ["Warehouse"];
    const get = vi.spyOn(api, "GET").mockImplementation((async (path: string) => ({
      data: {
        items: [],
        totalItems: path === "/api/warehouse/orders" ? 7 : 2,
        totalPages: 1,
        currentPage: 1,
        pageSize: 20,
      },
      response: new Response(),
    })) as never);
    mount();
    expect(await screen.findByText("7")).toBeInTheDocument();
    expect(await screen.findByText("2")).toBeInTheDocument();
    expect(get.mock.calls.map((call) => call[0])).not.toContain("/api/admin/statistics/overview");
    expect(screen.getByRole("link", { name: /Tồn kho/ })).toHaveAttribute("href", "/admin/inventory");
  });
});
