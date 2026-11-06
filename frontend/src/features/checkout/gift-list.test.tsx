import { render, screen } from "@testing-library/react";
import { expect, it } from "vitest";
import { GiftList } from "./gift-list";
import type { GiftedItem } from "./types";

it("quà checkout hiện đúng tên / phiên bản, giữ lý do khi không còn quà", () => {
  const gift: GiftedItem = {
    productId: 1,
    productVariantId: 7,
    productName: "Mì",
    variantLabel: "Cấp 1",
    primaryImageUrl: null,
    quantity: 2,
    promotionId: 5010,
    promotionName: "Mua 10",
    isAvailable: true,
    note: null,
  };
  const view = render(<GiftList gifts={[gift]} />);
  expect(screen.getByText(/Cấp 1/)).toBeInTheDocument();
  expect(screen.getByText("× 2")).toBeInTheDocument();
  expect(screen.getByText("Miễn phí")).toBeInTheDocument();
  view.rerender(<GiftList gifts={[{ ...gift, isAvailable: false, note: "Quà đã hết hàng" }]} />);
  expect(screen.getByText("Quà đã hết hàng")).toBeInTheDocument();
  expect(screen.queryByText("Miễn phí")).not.toBeInTheDocument();
});
