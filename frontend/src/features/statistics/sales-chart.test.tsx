import { fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { SalesChart } from "./sales-chart";
import type { SalesSeries } from "./statistics-api";

const point = (periodStart: string, netRevenue: number) => ({
  periodStart,
  orders: 5,
  cancelledOrders: 1,
  paidOrders: 4,
  grossRevenue: Math.max(netRevenue, 0) + 100_000,
  afterSaleRevenue: 0,
  refunds: 100_000,
  netRevenue,
});

const series: SalesSeries = {
  from: "2026-10-29",
  to: "2026-10-31",
  groupBy: "day",
  currency: "VND",
  points: [point("2026-10-29", 680_000), point("2026-10-30", -120_000), point("2026-10-31", 0)],
};

describe("SalesChart", () => {
  it("vẽ một cột cho mỗi kỳ có số liệu (kỳ = 0 không vẽ), có nhãn kỳ và tiêu đề theo ngày", () => {
    const { container } = render(<SalesChart series={series} />);
    expect(screen.getByRole("heading", { name: "Doanh thu thuần theo ngày" })).toBeInTheDocument();
    expect(container.querySelectorAll("path.fill-ink")).toHaveLength(2);
    expect(screen.getByText("29/10")).toBeInTheDocument();
  });

  it("rê chuột vào kỳ → hộp số liệu của kỳ đó (kể cả doanh thu âm)", () => {
    const { container } = render(<SalesChart series={series} />);
    const hitAreas = container.querySelectorAll('rect[fill="transparent"]');
    fireEvent.mouseEnter(hitAreas[1]);
    const tooltip = screen.getByRole("status");
    expect(tooltip).toHaveTextContent("30/10");
    expect(tooltip).toHaveTextContent("-120.000");
  });

  it("chuyển sang bảng số liệu", async () => {
    render(<SalesChart series={series} />);
    await userEvent.click(screen.getByRole("button", { name: "Xem dạng bảng" }));
    expect(screen.getAllByRole("row")).toHaveLength(4);
    expect(screen.getByText("680.000 ₫")).toBeInTheDocument();
  });
});
