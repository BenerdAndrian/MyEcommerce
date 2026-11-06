// Hiển thị lịch sử tồn (InventoryTransaction): nhãn loại, ảnh hưởng tới "có trong kho" / "giữ cho đơn", nhãn nguồn nhập.
// Số của enum = backend InventoryTransactionType / InventorySourceType (lưu dạng int, chỉ thêm cuối).

export const MOVEMENT_TYPE_LABEL: Record<number, string> = {
  0: "Nhập kho",
  1: "Điều chỉnh",
  2: "Giữ cho đơn",
  3: "Trả lại phần giữ",
  4: "Xuất bán",
  5: "Nhập hàng trả",
  6: "Chuyển đi kho khác",
  7: "Nhận từ kho khác",
  8: "Chuyển đổi (xuất)",
  9: "Chuyển đổi (nhập)",
  10: "Hủy / hao hụt",
  11: "Xuất nấu mẻ",
  12: "Nhập từ mẻ nấu",
  13: "Kiểm kê thiếu",
  14: "Kiểm kê thừa",
};

export const SOURCE_LABEL: Record<number, string> = {
  1: "Đơn đặt hàng (PO)",
  2: "Tồn đầu kỳ",
  3: "Hàng có sẵn",
  4: "Được tặng",
  5: "Hàng trả về",
  6: "Điều chỉnh",
  7: "Khác",
  8: "Điều chuyển",
  9: "Chuyển đổi",
  10: "Mua nhanh",
  11: "Nấu mẻ",
};

const IN_TYPES = new Set([0, 5, 7, 9, 12, 14]);
const OUT_TYPES = new Set([4, 6, 8, 10, 11, 13]);

// Thay đổi của dòng: field = cột bị ảnh hưởng, delta có dấu. Điều chỉnh lưu số có dấu; các loại khác lưu số dương.
export function movementEffect(type: number, quantity: number): { field: "onHand" | "reserved"; delta: number } {
  if (type === 2) return { field: "reserved", delta: quantity };
  if (type === 3) return { field: "reserved", delta: -quantity };
  if (IN_TYPES.has(type)) return { field: "onHand", delta: Math.abs(quantity) };
  if (OUT_TYPES.has(type)) return { field: "onHand", delta: -Math.abs(quantity) };
  return { field: "onHand", delta: quantity };
}

export function formatDelta(delta: number): string {
  return delta > 0 ? `+${delta.toLocaleString("vi-VN")}` : delta.toLocaleString("vi-VN");
}

// Tên dòng tồn: "Mì SiuKay — Hải sản · Cấp 1" (không có tùy chọn → chỉ tên sản phẩm)
export function stockTitle(row: { productName: string; variantLabel: string | null }): string {
  return row.variantLabel ? `${row.productName} — ${row.variantLabel}` : row.productName;
}
