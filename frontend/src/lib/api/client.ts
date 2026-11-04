import createClient, { type Middleware } from "openapi-fetch";
import { toApiError } from "./errors";
import type { components, paths } from "./schema";

// Client có kiểu cho trình duyệt: mọi đường dẫn / tham số / kết quả lấy từ OpenAPI của backend (sai tên field → lỗi lúc build).
// Đi qua BFF (/bff) nên không cần token ở đây.
export const api = createClient<paths>({ baseUrl: "/bff" });

// Lỗi HTTP → ném ApiError (một dạng lỗi cho toàn app), để TanStack Query / form xử lý thống nhất
// Vài endpoint cũ trả chuỗi thuần (text/plain, vd. PATCH /api/UserAddress/{id}/default → "set default thành công.");
// openapi-fetch mặc định đọc JSON nên báo lỗi dù backend đã làm xong → bọc chuỗi đó thành JSON.
const throwOnError: Middleware = {
  async onResponse({ response }) {
    if (response.ok) return plainTextAsJson(response);
    const body = await response
      .clone()
      .json()
      .catch(() => null);
    throw toApiError(response.status, body);
  },
};
api.use(throwOnError);

export async function plainTextAsJson(response: Response): Promise<Response | undefined> {
  if (!response.headers.get("content-type")?.startsWith("text/plain")) return undefined;
  const text = await response.clone().text();
  return new Response(JSON.stringify(text), {
    status: response.status,
    statusText: response.statusText,
    headers: { "content-type": "application/json" },
  });
}

export type Schemas = components["schemas"];
