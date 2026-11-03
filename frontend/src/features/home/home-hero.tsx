import { ArrowRight } from "lucide-react";
import Link from "next/link";
import { Button } from "@/components/ui/button";
import { ProductImage } from "@/features/catalog/product-image";
import type { ProductSummary } from "@/features/catalog/types";
import { formatMoney } from "@/lib/format";

// Cam kết hiển thị dưới hero: chỉ nêu tính năng hệ thống có thật (không số liệu bịa)
const PROMISES = [
  { title: "VNPay", text: "Thanh toán an toàn" },
  { title: "Toàn quốc", text: "Giao qua đơn vị vận chuyển" },
  { title: "Đổi trả", text: "Gửi yêu cầu ngay trong tài khoản" },
] as const;

// Hero chia đôi: trái là thông điệp + nút, phải là ảnh sản phẩm nổi bật thật (bán chạy nhất có ảnh) kèm thẻ giá.
export function HomeHero({ featured }: { featured: ProductSummary | null }) {
  return (
    <section className="mx-auto grid max-w-7xl gap-4 px-4 pt-6 lg:grid-cols-2">
      <div className="flex flex-col justify-between gap-10 rounded-3xl bg-secondary p-8 md:p-12">
        <div className="space-y-6">
          <p className="eyebrow flex items-center gap-2 text-foreground/70">
            <span className="size-2 rounded-full bg-accent ring-2 ring-foreground/80" aria-hidden />
            Mua sắm mọi ngành hàng
          </p>
          <h1 className="display text-5xl xl:text-6xl">
            Chọn đúng gu.
            <br />
            <span className="bg-accent px-2 box-decoration-clone">Giao tận nơi.</span>
          </h1>
          <p className="max-w-md text-base text-foreground/70">
            Từ công nghệ, gia dụng đến thời trang: so giá theo phiên bản, đặt hàng trong vài bước và theo dõi đơn tới
            khi nhận hàng.
          </p>
          <div className="flex flex-wrap gap-3">
            <Button asChild size="lg">
              <Link href="/products">
                Mua sắm ngay <ArrowRight />
              </Link>
            </Button>
            <Button asChild size="lg" variant="light">
              <Link href="/products?sort=bestSelling">Xem bán chạy</Link>
            </Button>
          </div>
        </div>
        <dl className="grid grid-cols-3 gap-4 border-t border-foreground/10 pt-6">
          {PROMISES.map((item) => (
            <div key={item.title} className="space-y-1">
              <dt className="display text-xl">{item.title}</dt>
              <dd className="text-xs text-foreground/60">{item.text}</dd>
            </div>
          ))}
        </dl>
      </div>

      <div className="relative min-h-80 overflow-hidden rounded-3xl bg-ink">
        {featured ? (
          <>
            <ProductImage
              src={featured.primaryImageUrl}
              alt={featured.productName}
              sizes="(min-width: 1024px) 50vw, 100vw"
              priority
              className="absolute inset-0"
            />
            <Link
              href={`/products/${featured.productID}`}
              className="absolute bottom-5 right-5 max-w-64 rounded-2xl bg-card/95 p-4 shadow-lg backdrop-blur transition-transform hover:-translate-y-0.5"
            >
              <p className="eyebrow">Nổi bật</p>
              <p className="mt-1 line-clamp-2 text-sm font-semibold">{featured.productName}</p>
              <p className="mt-1 text-sm font-bold tabular-nums">{formatMoney(featured.minPrice)}</p>
            </Link>
          </>
        ) : (
          <div className="flex h-full items-center justify-center p-10">
            <p className="display text-center text-4xl text-ink-foreground/20">Sản phẩm mới mỗi tuần</p>
          </div>
        )}
      </div>
    </section>
  );
}
