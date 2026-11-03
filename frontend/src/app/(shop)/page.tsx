import Link from "next/link";
import { Button } from "@/components/ui/button";

export default function HomePage() {
  return (
    <section className="space-y-6 py-12 text-center">
      <h1 className="text-3xl font-semibold tracking-tight sm:text-4xl">Mua sắm dễ dàng, giao hàng tận nơi</h1>
      <p className="mx-auto max-w-xl text-muted-foreground">
        Xem sản phẩm, đặt hàng, thanh toán VNPay và theo dõi đơn ở một nơi.
      </p>
      <Button asChild size="lg">
        <Link href="/products">Xem sản phẩm</Link>
      </Button>
    </section>
  );
}
