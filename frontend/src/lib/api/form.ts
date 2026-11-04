import { toApiError } from "./errors";

// Gửi multipart/form-data (có file, hoặc endpoint [FromForm]) thẳng qua BFF: openapi-fetch không dựng được FormData có kiểu.
// Lỗi HTTP → ApiError như mọi request khác; body không phải JSON (hoặc rỗng, vd. 204) → null.
export async function sendForm<T = unknown>(method: "POST" | "PUT", path: string, form: FormData): Promise<T> {
  const response = await fetch(`/bff${path}`, { method, body: form });
  const body = await response.json().catch(() => null);
  if (!response.ok) throw toApiError(response.status, body);
  return body as T;
}

export function postForm<T = unknown>(path: string, form: FormData): Promise<T> {
  return sendForm<T>("POST", path, form);
}

// Đối tượng phẳng → FormData (bỏ null / undefined); tên trường giữ nguyên (ASP.NET bind không phân biệt hoa thường)
export function toFormData(values: Record<string, string | number | boolean | Blob | null | undefined>): FormData {
  const form = new FormData();
  for (const [name, value] of Object.entries(values)) {
    if (value === null || value === undefined) continue;
    form.append(name, value instanceof Blob ? value : String(value));
  }
  return form;
}
