// Bản đồ nhỏ (OpenStreetMap nhúng) đánh dấu một toạ độ: xác nhận vị trí địa chỉ giao hàng / kho trước khi lưu
export function MapPreview({ latitude, longitude, title }: { latitude: number; longitude: number; title: string }) {
  const delta = 0.004;
  const bbox = [longitude - delta, latitude - delta, longitude + delta, latitude + delta].join(",");
  return (
    <iframe
      title={title}
      className="h-56 w-full rounded-xl border border-border"
      loading="lazy"
      src={`https://www.openstreetmap.org/export/embed.html?bbox=${bbox}&layer=mapnik&marker=${latitude},${longitude}`}
    />
  );
}
