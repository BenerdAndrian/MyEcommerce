import { ArrowRight } from "lucide-react";
import Link from "next/link";

// Đầu mục của một khu trên trang: nhãn nhỏ + tiêu đề lớn in hoa + liên kết "Xem tất cả" bên phải
export function SectionHeading({
  eyebrow,
  title,
  href,
  linkLabel = "Xem tất cả",
}: {
  eyebrow: string;
  title: string;
  href?: string;
  linkLabel?: string;
}) {
  return (
    <div className="mb-8 flex items-end justify-between gap-4">
      <div className="space-y-2">
        <p className="eyebrow">{eyebrow}</p>
        <h2 className="display text-3xl md:text-4xl">{title}</h2>
      </div>
      {href ? (
        <Link
          href={href}
          className="flex shrink-0 items-center gap-1 text-sm font-semibold underline-offset-4 hover:underline"
        >
          {linkLabel} <ArrowRight className="size-4" />
        </Link>
      ) : null}
    </div>
  );
}
