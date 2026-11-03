# Frontend — Next.js + TypeScript

Giao diện bán hàng online (storefront cho khách + khu quản trị) cho backend ASP.NET Core ở `../backend`.
Kiến trúc, quy ước và vai trò từng file: [docs/architecture.md](docs/architecture.md). Kế hoạch màn hình: [docs/screen-plan.md](docs/screen-plan.md).

## Chạy

```bash
cp .env.example .env.local      # sửa BACKEND_URL nếu backend không chạy ở 5062
npm install
npm run dev                     # http://localhost:3000
```

Backend phải chạy ở môi trường Development (cần SQL Server trong Docker).

Cấu hình thêm: `NEXT_PUBLIC_SHOP_NAME` (tên cửa hàng hiển thị), `IMAGE_REMOTE_HOSTS` lúc build (host ảnh được tối ưu, mặc định `res.cloudinary.com`; host khác vẫn hiển thị nhưng không tối ưu).

## Lệnh

| Lệnh | Việc |
|---|---|
| `npm run dev` | Chạy dev (Turbopack) |
| `npm run build` / `npm start` | Build và chạy bản production |
| `npm run typecheck` | Sinh kiểu route của Next + kiểm TypeScript |
| `npm run lint` / `npm run format` | ESLint / Prettier |
| `npm test` | Unit + component test (Vitest + Testing Library) |
| `npm run api:fetch` | Tải OpenAPI từ backend đang chạy → `openapi/backend.json` |
| `npm run api:types` | Sinh kiểu TypeScript từ OpenAPI → `src/lib/api/schema.d.ts` |

Đổi API ở backend → `npm run api:fetch && npm run api:types` → `npm run typecheck` báo mọi chỗ frontend dùng sai.
