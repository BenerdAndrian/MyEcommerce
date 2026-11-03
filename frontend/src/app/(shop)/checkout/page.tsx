import type { Metadata } from "next";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { CheckoutView } from "@/features/checkout/checkout-view";

export const metadata: Metadata = { title: "Thanh toán" };

export default function CheckoutPage() {
  return (
    <div className="mx-auto max-w-7xl space-y-8 px-4 py-10">
      <header className="space-y-2">
        <p className="eyebrow">Bước cuối</p>
        <h1 className="display text-4xl md:text-5xl">Thanh toán</h1>
      </header>
      {/* Mã phiên nằm trên URL (useSearchParams) → cần Suspense */}
      <Suspense fallback={<Skeleton className="h-96" />}>
        <CheckoutView />
      </Suspense>
    </div>
  );
}
