// Gợi ý slug từ tên tiếng Việt: bỏ dấu (kể cả đ), chữ thường, chỉ giữ a-z 0-9, nối bằng "-".
// Chỉ là gợi ý cho ô nhập; backend vẫn kiểm trùng.
export function slugify(text: string): string {
  return text
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .replace(/đ/g, "d")
    .replace(/Đ/g, "D")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "");
}
