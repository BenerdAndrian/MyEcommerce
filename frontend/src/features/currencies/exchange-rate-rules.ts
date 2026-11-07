// Tỷ giá: kiểu dữ liệu + kiểm form (hàm thuần, có test). Backend kiểm lại cùng luật (ExchangeRateService).

export type ExchangeRate = {
  id: number;
  fromCurrency: string;
  toCurrency: string;
  rate: number;
  source: string;
  effectiveAt: string;
  createdAt: string;
  createdByUserId: number | null;
  createdByUserName: string | null;
  note: string | null;
};

type RateForm = { from: string; to: string; rate: string; source: string; effectiveAt: string; note: string };
type RateBody = {
  fromCurrency: string;
  toCurrency: string;
  rate: number;
  source: string;
  effectiveAt?: string;
  note?: string;
};

// "25.350,5" hoặc "25350.5" → 25350.5 (người Việt hay gõ dấu chấm ngăn nghìn, dấu phẩy thập phân)
export function parseDecimal(raw: string): number | null {
  const text = raw.trim().replace(/\s/g, "");
  if (!text) return null;
  const normalized = text.includes(",") ? text.replace(/\./g, "").replace(",", ".") : text;
  if (!/^\d+(\.\d+)?$/.test(normalized)) return null;
  return Number(normalized);
}

export function parseRateForm(form: RateForm): RateBody | { error: string } {
  const fromCurrency = form.from.trim().toUpperCase();
  const toCurrency = form.to.trim().toUpperCase();
  if (!/^[A-Z]{3}$/.test(fromCurrency) || !/^[A-Z]{3}$/.test(toCurrency))
    return { error: "Mã tiền tệ gồm 3 chữ cái (ISO 4217), vd. USD, VND." };
  if (fromCurrency === toCurrency) return { error: "Hai tiền tệ phải khác nhau." };
  const rate = parseDecimal(form.rate);
  if (rate === null || rate <= 0) return { error: "Tỷ giá phải là số lớn hơn 0." };
  if (!form.source.trim()) return { error: "Ghi rõ nguồn tỷ giá." };
  // datetime-local là giờ máy người nhập → gửi UTC
  const effectiveAt = form.effectiveAt ? new Date(form.effectiveAt).toISOString() : undefined;
  return {
    fromCurrency,
    toCurrency,
    rate,
    source: form.source.trim(),
    effectiveAt,
    note: form.note.trim() || undefined,
  };
}
