import type { Metadata } from "next";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { PaymentResult } from "@/features/orders/payment-result";

export const metadata: Metadata = { title: "Kết quả đặt hàng" };

// Đích quay về của cổng thanh toán (cấu hình VnPay:ReturnUrl = <APP_ORIGIN>/checkout/result) và của đơn COD (?order=)
export default function CheckoutResultPage() {
  return (
    <div className="mx-auto max-w-7xl px-4 py-12">
      <Suspense fallback={<Skeleton className="mx-auto h-64 max-w-xl" />}>
        <PaymentResult />
      </Suspense>
    </div>
  );
}
