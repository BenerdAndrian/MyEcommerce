import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "@/lib/api/client";
import { ProductOfferBadges, ProductOffers, ProductOffersProvider } from "./product-offers";

vi.mock("@/lib/api/client", () => ({ api: { GET: vi.fn() } }));

beforeEach(() => vi.clearAllMocks());
const offer = {
  promotionId: 5010,
  name: "Mì tặng quà",
  scope: "product",
  variantIds: [7125],
  conditions: [{ type: 2, operator: 1, value: 10 }],
  rewards: [{ type: 2, giftName: "Móc khóa", giftQuantity: 1 }],
};

describe("ưu đãi trên giao diện", () => {
  it("gộp API cho nhiều thẻ và đổi gợi ý theo số lượng / phiên bản", async () => {
    vi.mocked(api.GET).mockResolvedValue({ data: [{ productId: 6119, offers: [offer] }] } as never);
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const view = (variantId: number, quantity: number) => (
      <QueryClientProvider client={client}>
        <ProductOffersProvider productIds={[6119, 1, 6119]}>
          <ProductOfferBadges productId={6119} />
          <ProductOfferBadges productId={1} />
          <ProductOffers productId={6119} variantId={variantId} quantity={quantity} />
        </ProductOffersProvider>
      </QueryClientProvider>
    );
    const result = render(view(7125, 9));
    expect(await screen.findByText(/Chọn thêm 1 sản phẩm/)).toBeInTheDocument();
    expect(screen.getByText("Tặng 1 × Móc khóa")).toBeInTheDocument();
    expect(screen.queryByText("Quà tặng")).not.toBeInTheDocument(); // thẻ sản phẩm không gắn nhãn quà tặng
    expect(api.GET).toHaveBeenCalledTimes(1);
    expect(api.GET).toHaveBeenCalledWith(
      "/api/promotions/product-offers",
      expect.objectContaining({ params: { query: { productIds: [1, 6119] } } }),
    );
    result.rerender(view(7125, 10));
    expect(screen.getByText(/đã đạt mốc/)).toBeInTheDocument();
    result.rerender(view(7127, 10));
    expect(screen.queryByRole("region", { name: "Ưu đãi sản phẩm" })).not.toBeInTheDocument();
  });
  it("API lỗi vẫn hiển thị nội dung sản phẩm và không hứa có ưu đãi", async () => {
    vi.mocked(api.GET).mockRejectedValue(new Error("Unavailable"));
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={client}>
        <ProductOffersProvider productIds={[6119]}>
          <p>Sản phẩm</p>
          <ProductOfferBadges productId={6119} />
        </ProductOffersProvider>
      </QueryClientProvider>,
    );
    await waitFor(() => expect(client.getQueryState(["product-offers", [6119]])?.status).toBe("error"));
    expect(screen.getByText("Sản phẩm")).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Xem điều kiện ưu đãi" })).not.toBeInTheDocument();
  });
});
