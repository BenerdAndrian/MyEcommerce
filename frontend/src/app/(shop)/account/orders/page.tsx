import type { Metadata } from "next";
import { OrderList } from "@/features/orders/order-list";

export const metadata: Metadata = { title: "Đơn hàng của tôi" };

export default function MyOrdersPage() {
  return (
    <div className="space-y-6">
      <header className="space-y-2">
        <p className="eyebrow">Tài khoản</p>
        <h1 className="display text-4xl">Đơn hàng của tôi</h1>
      </header>
      <OrderList />
    </div>
  );
}
