import Image from "next/image";
import { cn } from "@/lib/cn";

// Ảnh sản phẩm / danh mục: ảnh thật (Cloudinary, tối ưu bởi next/image) hoặc ô thay thế có chữ cái đầu khi chưa có ảnh.
// Khung giữ tỉ lệ cố định để lưới không bị nhảy khi ảnh tải.
export function ProductImage({
  src,
  alt,
  sizes,
  priority,
  className,
}: {
  src: string | null | undefined;
  alt: string;
  sizes: string;
  priority?: boolean;
  className?: string;
}) {
  return (
    <div className={cn("relative overflow-hidden bg-muted", className)}>
      {src ? (
        <Image
          src={src}
          alt={alt}
          fill
          sizes={sizes}
          priority={priority}
          className="object-cover transition-transform duration-500 group-hover:scale-105"
        />
      ) : (
        <div className="absolute inset-0 flex items-center justify-center" aria-hidden>
          <span className="display text-5xl text-foreground/15">{alt.trim().charAt(0) || "?"}</span>
        </div>
      )}
    </div>
  );
}
