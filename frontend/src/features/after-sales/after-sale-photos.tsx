import { ProductImage } from "@/features/catalog/product-image";

// Ảnh minh chứng khách gửi kèm yêu cầu đổi / trả (hàng lỗi, giao sai): khách xem lại, Admin / kho xem khi duyệt và kiểm hàng.
// Bấm ảnh mở bản gốc ở tab mới. Không có ảnh → không hiện gì.
export function AfterSalePhotos({ urls, title = "Ảnh khách gửi" }: { urls: readonly string[] | undefined; title?: string }) {
  if (!urls?.length) return null;
  return (
    <div className="space-y-2">
      <p className="text-sm font-medium">
        {title} ({urls.length})
      </p>
      <ul className="flex flex-wrap gap-2">
        {urls.map((url, index) => (
          <li key={url}>
            <a href={url} target="_blank" rel="noreferrer" aria-label={`Mở ảnh ${index + 1}`}>
              <ProductImage src={url} alt={`${title} ${index + 1}`} sizes="96px" className="size-24 rounded-lg" />
            </a>
          </li>
        ))}
      </ul>
    </div>
  );
}
