import { toApiError } from "./errors";

// Gửi multipart/form-data (có file) thẳng qua BFF: openapi-fetch không dựng được FormData có kiểu cho [FromForm].
// Lỗi HTTP → ApiError như mọi request khác; body không phải JSON (hoặc rỗng) → null.
export async function postForm<T = unknown>(path: string, form: FormData): Promise<T> {
  const response = await fetch(`/bff${path}`, { method: "POST", body: form });
  const body = await response.json().catch(() => null);
  if (!response.ok) throw toApiError(response.status, body);
  return body as T;
}
