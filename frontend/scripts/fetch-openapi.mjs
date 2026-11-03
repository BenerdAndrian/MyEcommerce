// Tải OpenAPI của backend đang chạy (Development) về openapi/backend.json, rồi chạy `npm run api:types` để sinh kiểu.
// BACKEND_URL mặc định http://localhost:5062.
import { mkdir, writeFile } from "node:fs/promises";

const base = process.env.BACKEND_URL ?? "http://localhost:5062";
const url = new URL("/swagger/v1/swagger.json", base);

const response = await fetch(url);
if (!response.ok) {
  console.error(`Không tải được ${url}: HTTP ${response.status}. Backend đã chạy ở môi trường Development chưa?`);
  process.exit(1);
}
const spec = await response.json();
await mkdir("openapi", { recursive: true });
await writeFile("openapi/backend.json", JSON.stringify(spec, null, 2) + "\n");
console.log(`Đã lưu openapi/backend.json (${Object.keys(spec.paths ?? {}).length} đường dẫn).`);
