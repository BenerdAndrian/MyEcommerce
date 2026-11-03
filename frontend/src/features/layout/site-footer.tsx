import { ArrowRight } from "lucide-react";
import Link from "next/link";
import { Button } from "@/components/ui/button";
import { getCategories } from "@/features/catalog/catalog-api";
import { shopName } from "@/lib/shop";

const FOOTER_CATEGORY_LIMIT = 6;

const SUPPORT_LINKS = [
  { href: "/account/orders", label: "Đơn hàng của tôi" },
  { href: "/account/returns", label: "Đổi trả & hoàn tiền" },
  { href: "/account", label: "Tài khoản" },
] as const;

async function loadCategories() {
  try {
    return (await getCategories()).slice(0, FOOTER_CATEGORY_LIMIT);
  } catch {
    return [];
  }
}

// Footer tối: dải xanh chanh kêu gọi tạo tài khoản, cột danh mục / hỗ trợ, bản quyền.
export async function SiteFooter() {
  const categories = await loadCategories();

  return (
    <footer className="mt-20 bg-ink text-ink-foreground">
      <div className="bg-accent text-accent-foreground">
        <div className="mx-auto flex max-w-7xl flex-col items-start justify-between gap-6 px-4 py-10 md:flex-row md:items-center">
          <div className="space-y-2">
            <p className="eyebrow text-accent-foreground/70">Thành viên</p>
            <p className="display max-w-xl text-3xl md:text-4xl">Tạo tài khoản, nhận ưu đãi và tích điểm mỗi đơn.</p>
          </div>
          <Button asChild size="lg">
            <Link href="/login">
              Đăng nhập / Đăng ký <ArrowRight />
            </Link>
          </Button>
        </div>
      </div>

      <div className="mx-auto grid max-w-7xl gap-10 px-4 py-14 sm:grid-cols-2 lg:grid-cols-4">
        <div className="space-y-3 lg:col-span-2">
          <p className="display text-3xl">{shopName}</p>
          <p className="max-w-sm text-sm text-ink-foreground/60">
            Mua sắm nhiều ngành hàng, thanh toán an toàn qua VNPay, theo dõi đơn và đổi trả ngay trong tài khoản.
          </p>
        </div>
        <FooterColumn
          title="Danh mục"
          links={[
            { href: "/products", label: "Tất cả sản phẩm" },
            ...categories.map((category) => ({
              href: `/products?category=${category.categoryID}`,
              label: category.categoryName,
            })),
          ]}
        />
        <FooterColumn title="Hỗ trợ" links={[...SUPPORT_LINKS]} />
      </div>

      <div className="border-t border-ink-foreground/10">
        <p className="mx-auto max-w-7xl px-4 py-6 text-xs text-ink-foreground/50">
          © {shopName}. Thanh toán được xử lý bởi VNPay.
        </p>
      </div>
    </footer>
  );
}

function FooterColumn({ title, links }: { title: string; links: { href: string; label: string }[] }) {
  return (
    <div className="space-y-4">
      <p className="eyebrow text-ink-foreground/50">{title}</p>
      <ul className="space-y-2 text-sm">
        {links.map((link) => (
          <li key={link.href}>
            <Link href={link.href} className="text-ink-foreground/80 hover:text-accent">
              {link.label}
            </Link>
          </li>
        ))}
      </ul>
    </div>
  );
}
