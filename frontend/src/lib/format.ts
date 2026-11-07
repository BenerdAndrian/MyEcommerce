// Định dạng hiển thị dùng chung. Số tiền là decimal của backend; VND không có phần lẻ, ngoại tệ theo chuẩn ISO của Intl.

const LOCALE = "vi-VN";

// Mã tiền tệ trống / sai (dữ liệu cũ, trường chưa gán) không được làm sập cả trang: hiện số kèm mã gốc, mã trống coi như VND
export function formatMoney(amount: number | null | undefined, currency: string | null | undefined = "VND"): string {
  if (amount === null || amount === undefined || Number.isNaN(amount)) return "—";
  const code = currency?.trim().toUpperCase() || "VND";
  try {
    return new Intl.NumberFormat(LOCALE, { style: "currency", currency: code }).format(amount);
  } catch {
    return `${new Intl.NumberFormat(LOCALE).format(amount)} ${code}`;
  }
}

// Backend trả thời gian UTC có hậu tố Z; hiển thị theo giờ của trình duyệt
export function formatDateTime(value: string | Date | null | undefined): string {
  const date = toDate(value);
  return date ? new Intl.DateTimeFormat(LOCALE, { dateStyle: "short", timeStyle: "short" }).format(date) : "—";
}

export function formatDate(value: string | Date | null | undefined): string {
  const date = toDate(value);
  return date ? new Intl.DateTimeFormat(LOCALE, { dateStyle: "medium" }).format(date) : "—";
}

// Ngày không hợp lệ hoặc là giá trị rỗng của C# (DateTime.MinValue = 0001-01-01, gặp ở dữ liệu seed) → coi như không có
function toDate(value: string | Date | null | undefined): Date | null {
  if (!value) return null;
  const date = typeof value === "string" ? new Date(value) : value;
  if (Number.isNaN(date.getTime()) || date.getUTCFullYear() < 1900) return null;
  return date;
}

// Người thao tác trên màn hình admin: tên đăng nhập backend trả kèm id; chỉ hiện "#id" khi người dùng không còn
export function formatUserName(name: string | null | undefined, id: number | null | undefined): string {
  if (name) return name;
  return id === null || id === undefined ? "—" : `#${id}`;
}

export function formatNumber(value: number | null | undefined): string {
  if (value === null || value === undefined) return "—";
  return new Intl.NumberFormat(LOCALE).format(value);
}
