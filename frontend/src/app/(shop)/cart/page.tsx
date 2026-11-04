import type { Metadata } from "next";
import { CartView } from "@/features/cart/cart-view";

export const metadata: Metadata = { title: "Giỏ hàng" };

// Giỏ hàng là dữ liệu riêng của từng người → hiển thị phía client: đã đăng nhập đọc qua BFF,
// chưa đăng nhập đọc giỏ lưu trên trình duyệt (thanh toán mới cần đăng nhập)
export default function CartPage() {
  return (
    <div className="mx-auto max-w-7xl space-y-8 px-4 py-10">
      <header className="space-y-2">
        <p className="eyebrow">Mua sắm</p>
        <h1 className="display text-4xl md:text-5xl">Giỏ hàng</h1>
      </header>
      <CartView />
    </div>
  );
}
