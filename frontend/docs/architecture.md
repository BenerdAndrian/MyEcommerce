# Kiến trúc frontend

Next.js 16 (App Router, Cache Components bật), React 19, TypeScript strict, Tailwind CSS 4.
Ngôn ngữ giao diện + chú thích code: tiếng Việt (giống backend).

**Phong cách** (2026-11-03): nền kem ấm, chữ đen đậm, điểm nhấn xanh chanh (`accent`), nút bo tròn, khối tối (`ink`) cho banner / footer / sidebar quản trị; tiêu đề in hoa font Archivo (`display`), nội dung Be Vietnam Pro. Màu + font khai báo một chỗ trong `app/globals.css`; tên cửa hàng từ `NEXT_PUBLIC_SHOP_NAME` (mỗi shop dùng nền tảng đặt riêng), máy chủ ảnh từ `IMAGE_REMOTE_HOSTS`.

## 1. Luồng dữ liệu

```
Trình duyệt ──/bff/api/...──▶ Next server (Route Handler BFF) ──Bearer JWT──▶ Backend ASP.NET Core
     ▲                              │ cookie httpOnly "shop_session" giữ JWT
     └────── JSON (không có token) ◀┘
```

- **BFF (backend-for-frontend)**: trình duyệt không bao giờ thấy JWT. Đăng nhập qua `/bff/auth/login`, server Next lưu token vào cookie httpOnly; mọi API khác đi qua `/bff/api/...`, server gắn `Authorization: Bearer` rồi chuyển tiếp.
- ⚙️ **Vì sao**: token trong `localStorage` bị XSS lấy cắp được; cookie httpOnly thì không. Không cần mở CORS ở backend (cùng origin). Phiên hết hạn xử lý một chỗ (BFF gặp 401 → xóa cookie).
- ⚙️ **CSRF**: cookie `SameSite=Lax` + BFF từ chối request ghi (POST/PUT/PATCH/DELETE) có `Origin` khác `APP_ORIGIN`.
- **Quyền**: frontend chỉ ẩn / hiện giao diện theo vai trò (đọc claim của token, không kiểm chữ ký). Quyền thật luôn do backend kiểm ở từng endpoint.

## 2. Thư mục

| Thư mục | Chứa gì | Quy tắc |
|---|---|---|
| `src/app/` | Route (trang, layout, Route Handler). `(shop)` = storefront, `(auth)` = đăng nhập, `admin/` = quản trị, `bff/` = proxy | Trang mỏng: ghép component của `features/`, không chứa logic nghiệp vụ |
| `src/components/ui/` | Primitive không biết nghiệp vụ: Button, Input, Card, Badge, Alert… | Nhận `className` để tùy biến; biến thể khai báo bằng `cva` |
| `src/components/common/` | Ghép từ `ui/`, dùng lại ở nhiều module: FormField, DataTable, Pagination, Money, StatusBadge, EmptyState, PageHeader | Không gọi API |
| `src/features/<module>/` | Component + hook nghiệp vụ theo module backend (auth, admin, catalog, cart…) | Gọi API qua `lib/api/client.ts`; một luật nghiệp vụ hiển thị chỉ ở một chỗ |
| `src/lib/` | Tiện ích không có giao diện: format, lỗi API, form, điều hướng | Hàm thuần, có test |
| `src/lib/server/` | Chỉ chạy trên server (`import "server-only"`): cấu hình, phiên, gọi backend, CSRF | Import nhầm vào client → lỗi build |

Ba lớp component: **ui** (viên gạch) → **common** (mảnh ghép dùng chung) → **features** (màn hình nghiệp vụ). Lớp dưới không import lớp trên.

## 3. Vai trò từng file (input → output)

### Hạ tầng phiên + BFF
- `lib/server/env.ts` — `serverEnv()` → `{ BACKEND_URL, APP_ORIGIN, NODE_ENV }` đã kiểm bằng zod; thiếu / sai → lỗi rõ (fail closed).
- `lib/auth/session-cookie.ts` — tên cookie phiên (một chỗ cho `proxy.ts` và `session.ts`).
- `lib/auth/token.ts` — `readToken(jwt, now)` → `SessionUser { id, userName, email, roles, expiresAt }` hoặc `null` (hỏng / hết hạn). Đọc claim tên dài của ASP.NET.
- `lib/auth/roles.ts` — `isStaff(roles)` (Admin / Warehouse / Accountant vào khu quản trị), `hasRole(roles, ...wanted)`.
- `lib/server/session.ts` — `getAccessToken()` → JWT còn hạn | null; `getSessionUser()`; `setSession(token, expiresAt)` (cookie httpOnly, Secure ở production, SameSite=Lax); `clearSession()`.
- `lib/server/csrf.ts` — ⚙️ `isTrustedWrite(request)` → true khi là GET/HEAD/OPTIONS hoặc `Origin` = `APP_ORIGIN`.
- `lib/server/backend.ts` — `backendFetch(path, init)` → `Response`: gọi backend từ server, tự gắn token (tắt bằng `auth: false`), không cache.
- `app/bff/[...path]/route.ts` — ⚙️ proxy GET/POST/PUT/PATCH/DELETE `/bff/api/*` → backend `/api/*`: chặn CSRF, chỉ cho `/api`, bỏ header hop-by-hop / cookie, gắn Bearer, stream body hai chiều; backend lỗi mạng → 502; 401 → xóa cookie.
- `app/bff/auth/login/route.ts` — `POST { username, password }` → `{ user, deletionRequestCancelled }` + đặt cookie; lỗi backend trả nguyên `{ message }`; backend không chạy → 502.
- `app/bff/auth/logout/route.ts` — `POST` → 204, xóa cookie.
- `app/bff/auth/session/route.ts` — `GET` → `{ user | null }` (không bao giờ trả token).
- `proxy.ts` — chặn lạc quan `/admin`, `/account`, `/cart`, `/checkout` khi chưa đăng nhập → `/login?next=…`.

### API phía client
- `lib/api/client.ts` — `api` (openapi-fetch, baseUrl `/bff`): đường dẫn / tham số / kết quả có kiểu từ OpenAPI; middleware ném `ApiError` khi HTTP lỗi.
- `lib/api/schema.d.ts` — **sinh tự động** (`npm run api:types`), không sửa tay.
- `lib/api/errors.ts` — `ApiError { status, message, fieldErrors, traceId }`; `toApiError(status, body)` gộp 2 dạng lỗi của backend (`{ message, traceId }` và ProblemDetails `{ errors }` → tên field kiểu form `items.0.quantity`); `errorMessage(e)`.
- `lib/forms.ts` — `applyServerErrors(error, setError, rename?)` → gắn lỗi 400 của backend vào đúng ô form (`rename` khi tên field backend khác tên ô, vd. `password` → `newPassword`); true nếu gắn được.
- `app/providers.tsx` — TanStack Query (staleTime 30 s, không thử lại lỗi 4xx) + `SessionProvider`.
- `features/auth/session-context.tsx` — `useSession()` → `{ user, isLoading, login, logout, signOut }`; đăng nhập / đăng xuất xóa toàn bộ cache (dữ liệu người trước không lộ sang người sau). ⚙️ `signOut(redirectTo)` = đăng xuất rồi **tải lại hẳn** trang đích: Next 16 giữ các trang đã xem ở dạng ẩn trong DOM, chuyển trang phía client sẽ để lại dữ liệu / ô mật khẩu của người trước. Mọi nút Đăng xuất dùng hàm này.

### Component
- `components/ui/button.tsx` — `Button` (variant primary/accent/light/secondary/outline/ghost/danger/link, size sm/md/lg/icon, `loading` (nút `icon` đang chờ chỉ hiện vòng xoay), `asChild`: truyền thẳng một phần tử con cho `Slot`).
- `components/ui/slot.tsx` — `Slot`: gộp props / ref / className vào phần tử con (cho `asChild`, FormField).
- `components/ui/input.tsx` — `Input`, `Textarea`, `Select`, `Label` cùng kiểu viền / focus / lỗi (`aria-invalid`).
- `components/ui/card.tsx` — `Card`, `CardHeader`, `CardTitle`, `CardDescription`, `CardContent`, `CardFooter`.
- `components/ui/feedback.tsx` — `Badge` (tone neutral/accent/ink/info/success/warning/danger), `Alert` (info/success/warning/danger), `Skeleton`.
- `components/ui/spinner.tsx` — biểu tượng đang tải có `aria-label`.
- `components/common/form-field.tsx` — `FormField name label hint required` + một ô nhập con: tự `register`, nối nhãn / gợi ý / lỗi bằng id + aria.
- `components/common/data-table.tsx` — `DataTable columns rows rowKey isLoading onRowClick`: khung chờ khi tải, EmptyState khi rỗng, cuộn ngang trên điện thoại.
- `components/common/pagination.tsx` — phân trang bằng nút (client), khớp `PagedResult` của backend (trang bắt đầu từ 1).
- `components/common/link-pagination.tsx` — `LinkPagination currentPage totalPages hrefFor` phân trang bằng liên kết (server, có URL riêng); `pageWindow(current, total)` → trang đầu / cuối / quanh trang hiện tại, `null` = "…".
- `components/common/data-display.tsx` — `Money amount currency original` (giá gạch khi giảm), `StatusBadge value map` + kiểu `StatusMap` (mỗi enum khai báo nhãn + màu một lần), `EmptyState`, `PageHeader`.
- `components/common/demo-banner.tsx` — dải "Bản demo — không bán hàng thật" khi `NEXT_PUBLIC_DEMO_MODE=true`.

### Catalog (storefront)
- `features/catalog/types.ts` — kiểu dữ liệu catalog đúng như backend trả (endpoint trả `IActionResult` nên OpenAPI chưa có kiểu); `PRODUCT_SORTS` = cách sắp xếp backend hỗ trợ (newest / sold / price / name).
- `features/catalog/catalog-api.ts` — ⚙️ đọc công khai từ Server Component với `use cache` + `cacheLife` (sản phẩm vài phút, danh mục vài giờ), không gửi token nên cache dùng chung an toàn. `getProducts(query)` → `PagedResult<ProductSummary>`; `getCategories()`; `getProductDetail(id)` → `{ product, images, variants, options }` hoặc `null` (404 / ngừng bán); `productSearchParams(query)` → tham số backend.
- `features/catalog/product-filters.ts` — bộ lọc trên URL: `parseProductQuery(searchParams)` → `ProductQuery` (bỏ giá trị sai); `productsHref(query, patch)` → URL mới (đổi bộ lọc về trang 1).
- `features/catalog/variant-selection.ts` — chọn phiên bản: `resolveVariant(variants, options, selection)` → biến thể | null; `isValueAvailable(...)`; `initialSelection(...)` theo biến thể mặc định; `selectValue(...)` bấm giá trị không có tổ hợp → nhảy sang biến thể bán được gần nhất.
- `features/catalog/product-image.tsx` — `ProductImage src alt sizes` (ô thay thế chữ cái đầu khi không có ảnh); `isOptimizableImage(src)`: host trong `IMAGE_REMOTE_HOSTS` → tối ưu, host khác → hiện nguyên bản thay vì lỗi trang.
- `features/catalog/product-card.tsx` — `ProductCard`, `ProductGrid` (nhãn Hết hàng / Bán chạy, giá hoặc "Từ …").
- `features/catalog/category-tile.tsx` — ô danh mục tối, tên in hoa, nút mũi tên màu nhấn.
- `features/catalog/product-gallery.tsx` — ảnh lớn + dải ảnh nhỏ (client).
- `features/catalog/purchase-panel.tsx` — giá theo biến thể + chip tùy chọn; `children(variant)` để gắn hành động.
- `features/cart/add-to-cart.tsx` — `AddToCart variantId disabled`: số lượng + `POST /api/Cart/items` (chỉ Customer); chưa đăng nhập → `/login?next=…`; nhân viên thấy lý do không mua được. `product-purchase.tsx` ghép `PurchasePanel` + `AddToCart` phía client.

### Giỏ hàng, địa chỉ, checkout, thanh toán
- `features/cart/cart-api.ts` — `useCart()` → dòng giỏ; `useCartCalculation(ids)` → `POST /api/Cart/select` (giá sau khuyến mại tự động của các dòng chọn); `useUpdateCartQuantity`, `useRemoveCartItem`; `CART_QUERY_KEY` dùng chung.
- `features/cart/cart-view.tsx` — trang giỏ: lưu dòng **bỏ chọn** (dòng mới tự được chọn), đổi số lượng, xóa, tóm tắt; "Thanh toán" chốt danh sách chọn ở backend rồi sang `/checkout`.
- `features/cart/cart-addons.tsx` — `CartItemAddOns` dưới mỗi dòng giỏ: dịch vụ đã chọn + cảnh báo của backend; mở → `GET api/products/{id}/addons?quantity=` (bật / tắt, ô chữ có giới hạn, chọn một lựa chọn; hết vật tư → khóa), lưu = thay cả bộ `PUT api/Cart/items/{id}/addons`; `toSelections` (pure). Checkout đọc lại add-on từ giỏ.
- `components/common/quantity-stepper.tsx` — tăng / giảm số lượng dùng chung (thêm vào giỏ, dòng giỏ).
- `features/account/address-api.ts` — `useAddresses`, `useProvinces`, `useWards` (tỉnh/thành, phường/xã từ backend), `previewAddress(input)` → `{ previewToken, latitude, longitude, needsConfirmation }`, `useCreateAddress`, `formatAddress(address)` → một dòng địa chỉ.
- `features/account/address-form.tsx` — thêm địa chỉ Việt Nam: nhập → xem vị trí gợi ý trên bản đồ OpenStreetMap → xác nhận hoặc "Dùng vị trí hiện tại" → lưu (backend bắt buộc previewToken + toạ độ đã xác nhận). Đổi ô địa chỉ → phải xem lại vị trí.
- `features/account/address-picker.tsx` — chọn địa chỉ đã lưu (radio) hoặc thêm mới; chưa có địa chỉ → mở sẵn form.
- `features/checkout/checkout-api.ts` — `createCheckoutFromCart()` → phiên mới; `useCheckoutSession(id)`; ⚙️ `useCheckoutChange(id)` một mutation cho mọi thay đổi (địa chỉ, cách giao từng sản phẩm, thanh toán, mã giảm giá, ghi chú), backend trả phiên đã tính lại → ghi thẳng vào cache, frontend không tự tính tiền.
- `features/checkout/checkout-view.tsx` — trang thanh toán 4 bước; mã phiên trên URL (`?session=`), phiên hết hạn (30 phút) → tạo lại; lỗi mã giảm giá hiện dưới ô nhập, lỗi khác ở đầu trang.
- `features/checkout/checkout-extras.tsx` — `VoucherPicker` (voucher dùng được trong ví → `POST promotions { voucherId }`, bấm lại để gỡ), `LoyaltyBox` (`GET loyalty-points`: số dư, tối thiểu, tối đa cho đơn; dùng N / tối đa / bỏ; `clampPoints`), `InsuranceToggle` (`PUT shipping-insurance`, phí báo lại trong phí vận chuyển). `useCheckoutChange` thêm `applyVoucher`, `removeVoucher`, `loyalty`, `insurance`; mỗi thay đổi đọc lại lựa chọn dùng điểm.
- `features/checkout/order-summary.tsx` — bảng tiền chỉ hiện số backend tính (tổng = `totalPromotionAppliedOrderPrice`).
- `features/checkout/place-order-button.tsx` — `POST /api/Order { checkoutSessionId }` → online: chuyển sang `paymentUrl` (VNPay); không online: `/checkout/result?order=`. Đặt xong tải lại giỏ.
- `features/orders/payment-status.ts` — `PAYMENT_STATUS` (nhãn + màu), `shouldKeepWaiting`, `canRetryPayment` (online, Pending, chưa quá `paymentExpiresAt`).
- `features/orders/payment-result.tsx` — ⚙️ không tin tham số cổng mang về: gửi nguyên tham số cho `GET /api/payments/vnpay/return` (backend kiểm chữ ký, trả mã đơn), đọc trạng thái **theo DB** từ `GET /api/Order/me/{id}` (chỉ IPN có chữ ký mới đổi được), hỏi lại 3 giây/lần tối đa 90 giây; còn hạn → "Thanh toán lại" (`POST /api/payments/vnpay/{orderId}/payment-url`).

### Tài khoản và đơn hàng của khách
- `features/account/account-nav.ts` + `account-sidebar.tsx` — menu khu tài khoản khai báo một chỗ; `app/(shop)/account/layout.tsx` khung chung.
- `features/account/profile-api.ts` — `useProfile()` → `GET /api/User/me`; `useUpdateProfile()` → `PATCH /api/User/me` (họ tên, ghi hồ sơ mới vào cache); `requestPhoneCode(phone)` + `useLinkPhone()` → gắn / đổi SĐT bằng OTP (`api/Auth/phone/link/otp`, `api/Auth/phone/link`). `profile-form.tsx` (`/account/profile`) — tên đăng nhập (cố định), họ tên, email (đổi ở Bảo mật), SĐT + trạng thái xác minh, đổi số: nhập số → gửi mã → nhập mã. `account-overview.tsx` — tổng quan: thông tin, email đã xác thực chưa, lịch xóa tài khoản, địa chỉ mặc định, lối tắt.
- `features/account/address-book.tsx` — sổ địa chỉ: thêm, đặt mặc định (`useSetDefaultAddress`), xóa có hỏi lại (`useDeleteAddress`).
- `features/account/account-deletion.tsx` — khối Xóa tài khoản trong trang Bảo mật: lý do mẫu (`GET api/Auth/deletion-reasons`) + góp ý, mật khẩu, ô xác nhận → `POST api/Auth/delete-account` → `signOut` sang trang đăng nhập kèm thông báo; còn việc dở → backend 409 hiện nguyên danh sách. `account-deletion-notice.ts` — `deletionNoticeHref(status)` → URL, `loginNotice(notice, until)` → nội dung thông báo (một chỗ cho cả hai chiều).
- `features/wishlist/wishlist-api.ts` — `useWishlist()` (chỉ gọi khi đã đăng nhập), `isInWishlist(items, productId)`, `useToggleWishlist()` (thêm / bỏ, xong tải lại danh sách). `wishlist-button.tsx` — nút tim ở trang chi tiết (chưa đăng nhập → `/login?next=`). `wishlist-view.tsx` (`/account/wishlist`) — lưới sản phẩm đã lưu, bỏ từng sản phẩm, rỗng → mời xem sản phẩm.
- `features/account/account-security.tsx` (`/account/security`) — email + trạng thái xác thực + gửi lại liên kết; đổi email (cần mật khẩu, chỉ đổi khi bấm liên kết gửi tới email mới); ⚙️ đổi mật khẩu → backend làm mọi phiên hết hiệu lực → đăng nhập lại ngay bằng mật khẩu mới để khách không bị đá ra.
- `features/orders/order-status.ts` — ⚙️ một chỗ cho trạng thái đơn: `ORDER_STATUS` (nhãn + màu), `ORDER_PROGRESS` + `progressStep(status)` (5 bước, đơn hủy / trả = -1), `orderActions(input)` → `{ cancelNow, requestCancel, confirmReceived, retryPayment }` khớp luật backend (hủy ngay khi chờ xác nhận + chưa trả; yêu cầu hủy khi hàng chưa rời kho và chưa có yêu cầu; xác nhận đã nhận khi `Delivered`), `CANCEL_REASONS`, `CANCEL_REQUEST_STATUS`, `SHIPMENT_EVENT_LABELS`. Backend vẫn kiểm lại mọi hành động.
- `features/orders/orders-api.ts` — `useMyOrders` (mới nhất trước), `useMyOrder(id)`, `useOrderTracking(id)`, `useMyCancelRequests`, ⚙️ `useOrderAction(id)` một mutation cho hủy ngay / yêu cầu hủy / đã nhận / thanh toán lại (thanh toán lại → chuyển sang cổng).
- `features/orders/order-list.tsx` — tab lọc theo nhóm trạng thái, mỗi đơn: ảnh sản phẩm, trạng thái đơn + thanh toán, hạn thanh toán, tổng tiền.
- `features/orders/order-detail.tsx` — tiến trình, hành động theo `orderActions`, yêu cầu hủy (trạng thái + lý do từ chối), sản phẩm, vận chuyển + hành trình, địa chỉ, tiền. `cancel-request-form.tsx` — chọn lý do, "Khác" bắt buộc ghi chú.

### Đổi / trả (khách)
- `features/after-sales/after-sale-rules.ts` — ⚙️ một chỗ cho enum + luật hiển thị: `AfterSaleType`, `REQUEST_STATUS`, `INSPECTION_STATUS`, `RETURN_REASONS` / `EXCHANGE_REASONS` (hai enum khác nhau ở backend; `customerPaid` = lý do phía khách, khách chịu phí gửi trả), `RETURN_METHODS` (hãng tới lấy / tự gửi; mang tới cửa hàng thuộc module cửa hàng, không mở), `canRequestAfterSale(orderStatus, item)` (đơn đã (một phần) giao, không phải quà), `afterSaleActions(...)` → `{ cancel, submitSelfShip, pay }`, nhãn khoản thu / vận đơn.
- `features/after-sales/after-sales-api.ts` — `useMyAfterSales(page)`, `useAfterSale(id)`, `useAfterSaleLogistics(id)`; `afterSaleFormData(input)` → multipart đúng tên trường `ReturnRequestModel` / `ExchangeRequestModel` (có ảnh); `useCreateAfterSale()` gửi thẳng `fetch` qua BFF (openapi-fetch không gửi file); `useAfterSaleAction(id)` hủy / khai mã vận đơn tự gửi / mở link VNPay.
- `features/catalog/catalog-client.ts` — `useProductVariants(productId)` (phiên bản + tùy chọn qua BFF, dùng ở màn đã đăng nhập); `variant-selection.ts` 🆕 `variantLabel(variant, options)` → "Xanh · 256GB".
- `after-sale-request-form.tsx` (`/account/orders/[id]/after-sale?item=`) — trả / đổi, lý do, số lượng, phiên bản đổi sang (cùng sản phẩm, có giá), cách gửi trả, địa chỉ (lấy hàng và / hoặc nhận hàng đổi, dùng `AddressPicker`), đồng ý trả trước phần chênh phí gửi trả (lý do phía khách + hãng tới lấy), ghi chú, tối đa 5 ảnh. Mọi điều kiện còn lại backend báo lỗi.
- `after-sale-list.tsx` (`/account/returns`) + `after-sale-detail.tsx` (`/account/returns/[id]`) — danh sách phân trang; chi tiết: phản hồi của shop, sản phẩm (ghép từ đơn), lý do, kết quả kiểm hàng, hạn / mốc bàn giao, vận đơn, khoản cần trả + nút VNPay, form khai mã vận đơn tự gửi, hủy khi chờ duyệt. Nút "Đổi / trả" ở từng sản phẩm của chi tiết đơn.

### Hoàn tiền + hóa đơn điện tử (khách)
- `features/orders/order-refunds.tsx` — `useOrderRefunds(orderId)` (`GET api/Order/me/{id}/refunds`), `REFUND_STATUS` (khách chỉ thấy: đang xử lý / đang chuyển tiền / đã hoàn / đang xử lý lại), `refundReasonLabel`; khối "Hoàn tiền" trong chi tiết đơn (ẩn khi không có khoản nào), liên kết tới yêu cầu đổi / trả.
- `features/invoices/invoice-api.ts` — người mua theo đơn (`invoice-info`, 204 = chưa khai), hóa đơn đã phát hành (404 = chưa có → null), mặc định của khách (`api/users/me/invoice-profile`, xóa = bỏ mặc định).
- `features/invoices/invoice-buyer-form.tsx` — `buyerSchema` khớp `InvoiceBuyerRules` (công ty: tên + MST 10 / 10-3 số + địa chỉ; cá nhân: MST 10 / 12 số tùy chọn); một form cho đơn và cho mặc định.
- `features/invoices/order-invoice.tsx` — khối "Hóa đơn điện tử" trong chi tiết đơn: đã phát hành → số, ký hiệu, mã tra cứu; chưa → khai / sửa người mua cho đơn (backend khóa khi hóa đơn đã lập). Trang Hồ sơ có "Thông tin xuất hóa đơn mặc định".

### Đánh giá + bình luận
- `features/reviews/reviews-api.ts` — `useProductRatings`, `useProductComments`, `useCommentImages(id, enabled)` (danh sách chỉ có số ảnh → đọc chi tiết khi bấm xem), `useRateProduct` (chưa có → POST, có rồi → PATCH), `useCommentActions` (tạo / trả lời multipart, xóa, thích), `ratingSummary` (trung bình 1 số lẻ + số lượt từng mức), `commentFormData`.
- `features/reviews/product-reviews.tsx` — khu "Đánh giá" cuối trang sản phẩm: tóm tắt sao, chấm sao của tôi (nhận ra bằng tên đăng nhập), form bình luận + ảnh (≤ 200 ký tự, ≤ 5 ảnh), bình luận + trả lời 1 cấp, nhãn "Cửa hàng" cho bình luận của shop, xóa của mình, "Hữu ích". Chỉ người đã mua được chấm / bình luận — backend kiểm, frontend hiện lỗi.

### Thông báo
- `features/notifications/notification-link.ts` — ⚙️ `parseNotificationData(raw)` (JSON hỏng → `{}`), `notificationHref(data, staff)` dựng route frontend theo `entityType` + id (đường `link` backend gửi không khớp route frontend); khách → khu tài khoản, nhân viên → khu quản trị.
- `notifications-api.ts` — `useUnreadCount()` (hỏi lại 60 s khi tab đang mở, chỉ khi đã đăng nhập), `useMyNotifications()`, `useNotificationAction()` (đọc 1 / đọc hết / xóa 1 / xóa hết).
- `notification-list.tsx` — `NotificationBell` trong header (số chưa đọc), trang `/account/notifications` (bấm → đánh dấu đã đọc + mở nơi liên quan).
- Chưa realtime: backend có SignalR (`/hubs/notifications`) nhưng BFF chưa chuyển tiếp WebSocket và JWT nằm trong cookie httpOnly → cần quyết định cách nối (xem `screen-plan.md`).

### Chat với cửa hàng (module tùy chọn)
- `features/chat/chat-api.ts` — `useMyConversation()` (404 "chưa bật" → `"disabled"`), `useMyMessages()` (trang mới → cũ, hỏi lại 8 s khi tab mở, "xem tin cũ hơn" bằng `nextBeforeId`), `flattenMessages` (cũ → mới, bỏ trùng), ⚙️ `useSendMessage()` gửi multipart kèm `ClientKey` sinh một lần cho mỗi tin (gửi lại sau lỗi không tạo tin trùng), `attachmentUrl(id)` (ảnh riêng tư → link tải có hạn).
- `features/chat/customer-chat.tsx` (`/account/chat`, `?order=` gắn ngữ cảnh đơn cho tin đầu) — khung chat, ảnh đính kèm (≤ 3), Enter để gửi, bị chặn → báo. Chi tiết đơn có "Chat với cửa hàng về đơn này".

### Quản trị: người dùng (Admin)
- `features/users/user-status.ts` — `accountStatus(user)` → active / locked / deleted / pendingDeletion (đã đóng > khóa > chờ xóa) + `ACCOUNT_STATUS` (nhãn + màu) + `ACCOUNT_STATUS_FILTERS` (đúng giá trị `Status` của `GET api/User`); `removableRoles(roles, primary)` (không bao giờ gỡ vai trò chính), `addableRoles(all, current)`.
- `features/users/user-filters.ts` — bộ lọc trên URL `?q=&status=&role=&page=`: `parseUserQuery(params)` (bỏ giá trị sai, mặc định active / trang 1), `usersHref(query, patch)` (đổi bộ lọc → trang 1, mặc định không ghi lên URL).
- `features/users/users-api.ts` — `useAdminUsers(query)` → `PagedResult<AdminUser>` (giữ bảng cũ khi đổi trang), `useAdminUser(id)`, `useRoleNames()` (`GET api/Role`), `useLockReasons()` (mẫu lý do `AccountLock`), `useUserAction(id)` một mutation cho khóa / mở khóa / thêm / gỡ vai trò / đóng tài khoản → tải lại danh sách + chi tiết.
- `features/users/user-list.tsx` (`/admin/users`) — tìm tên đăng nhập / email, lọc trạng thái + vai trò, bảng (tên, vai trò chính tô đậm, email đã xác thực chưa, trạng thái, ngày tạo), phân trang.
- `features/users/user-detail.tsx` (`/admin/users/[id]`) — thông tin (email / SĐT đã xác thực chưa, lý do khóa, yêu cầu xóa), vai trò (thêm / gỡ; vai trò mới hiệu lực từ lần đăng nhập sau), khóa (mẫu và / hoặc tự nhập, ẩn với chính mình) / mở khóa, đóng tài khoản (phải tích xác nhận, ẩn với chính mình). Luật thật ở backend (role vận hành cần email đã xác thực, không khóa Admin cuối cùng, còn việc dở thì không đóng); lỗi hiện nguyên thông báo backend, form giữ nội dung khi lỗi.

### Quản trị: catalog (Admin)
- `components/common/confirm-button.tsx` — `ConfirmButton onConfirm` nút cho thao tác khó hoàn tác: bấm lần đầu hiện "Xác nhận / Thôi" tại chỗ (không dùng `window.confirm`).
- `lib/slug.ts` — `slugify(text)` → slug không dấu (kể cả đ), chỉ là gợi ý; backend kiểm trùng.
- `features/catalog-admin/entity-manager.tsx` — `EntityManager` khung chung bảng + form thêm / sửa + xóa có xác nhận; mỗi màn khai báo cột, `FieldSpec[]` (tên, nhãn, giới hạn = validator backend, bắt buộc, nhiều dòng, `slugFrom` tự gợi ý slug khi thêm mới — sửa bản ghi cũ không tự đổi slug), `toValues`, `onSave`, `onDelete`, `rowActions`. `buildSchema(fields)` → zod (trim, bắt buộc, độ dài).
- `features/catalog-admin/taxonomy-api.ts` — danh mục (`api/Category`), thương hiệu (`api/brands`, phân trang, tìm), tag (`api/tags`, sửa bằng PATCH kèm `tagId`, bật / tắt). Lưu → tải lại danh sách.
- `features/catalog-admin/taxonomy-managers.tsx` (`/admin/categories`, `/admin/brands`, `/admin/tags`) — ba màn trên `EntityManager`. Còn sản phẩm → backend 409, hiện nguyên thông báo.
- `features/catalog-admin/product-rules.ts` — enum `ProductType` / `StockTracking` + nhãn; `productFormSchema` (không tùy chọn → bắt buộc giá; tồn đầu kỳ số nguyên ≥ 0); `acceptsInitialStock` (chỉ hàng có tồn riêng, không tùy chọn); `toCreatePayload` / `toUpdatePayload` (form → DTO backend, chỉ gửi kho có tồn > 0); `productLevelAttributes` + `toAttributeInputs(attrs, raw)` → giá trị đúng kiểu (chữ / số / có-không / số nguyên) + lỗi từng ô (thiếu thông số bắt buộc của danh mục).
- `features/catalog-admin/product-admin-filters.ts` — URL `?q=&category=&brand=&status=&page=` ↔ `AdminProductQuery`.
- `features/catalog-admin/product-admin-api.ts` — `useAdminProducts(query)` (Admin thấy cả ngừng bán / nguyên liệu), `useAdminProduct(id)`, `useWarehouses()`, `useCategoryTemplates(categoryId)` (thông số theo danh mục), `useProductMutations()` tạo / sửa / bật-tắt bán / xóa.
- `features/catalog-admin/product-admin-list.tsx` (`/admin/products`) — tìm, lọc danh mục / thương hiệu (trang đầu) / trạng thái, ảnh + giá thấp–cao + đã bán + nhãn loại / hết hàng, nút Mở / Ngừng bán trên dòng.
- `features/catalog-admin/product-form.tsx` (`/admin/products/new`, khối đầu của `/admin/products/[id]`) — tạo: thông tin chung, có / không tùy chọn, giá + SKU + tồn đầu kỳ từng kho (không tùy chọn), thông số của danh mục; tạo xong → trang chi tiết. Sửa: chỉ thông tin chung.
- `features/catalog-admin/product-admin-detail.tsx` (`/admin/products/[id]`) — form sửa, option + phiên bản, thông số đang có, xóa (đã có đơn / tồn → backend từ chối, gợi ý ngừng bán).
- `features/catalog-admin/variant-rules.ts` — `parseValueList("Đen, Trắng")` (bỏ trống / trùng), `variantLabel(variant, options)` → "Đen / M" hoặc "Mặc định", `combinationCount` (tích giá trị đã chọn; giới hạn `MAX_COMBINATIONS` = backend).
- `features/catalog-admin/variant-api.ts` — `useProductOptions`, `useProductVariants` (backend 2026-11-04 trả `isActive`), `useVariantAction` một mutation cho thêm / xóa option, thêm / xóa giá trị, sinh phiên bản theo tổ hợp (gọi lại an toàn: tổ hợp đã có bị bỏ qua), tạo phiên bản mặc định, sửa SKU / mã vạch / giá, bật / tắt, xóa → tải lại option + phiên bản + sản phẩm.
- `features/catalog-admin/variant-manager.tsx` — khối Tùy chọn (thêm option kèm giá trị; sản phẩm đã có phiên bản phải nhập "giá trị cho các phiên bản đang có"), Tạo phiên bản theo tổ hợp (chọn giá trị, giá, tiền tố SKU), Phiên bản mặc định (khi chưa có option lẫn phiên bản), bảng phiên bản + form sửa.

- `features/catalog-admin/entity-manager.tsx` ✏️ `FieldSpec.choices` → ô chọn thay cho ô chữ (vd. kiểu dữ liệu thông số).
- `features/catalog-admin/product-rules.ts` ✏️ `toAttributeValue(dataType, text)` → đúng một cột giá trị hoặc lỗi (dùng chung cho tạo sản phẩm và sửa thông số), `attributeRawValue(stored)` (ngược lại), nhãn `ATTRIBUTE_DATA_TYPE_LABEL` / `ATTRIBUTE_LEVEL_LABEL`.
- `features/catalog-admin/spec-api.ts` — thư viện thông số (`api/attributes`), mẫu tùy chọn (`api/admin/option-templates` + giá trị), mẫu của danh mục (`GET/PUT api/admin/categories/{id}/templates|option-templates|attributes`, PUT thay cả danh sách, thứ tự = hiển thị), thông số của sản phẩm (`api/products/{id}/attributes`).
- `features/catalog-admin/spec-managers.tsx` — `/admin/attributes` (trên `EntityManager`; đổi kiểu khi đã dùng → backend từ chối), `/admin/option-templates` (thêm mẫu kèm giá trị, thêm / xóa giá trị; giá trị đã sao chép vào sản phẩm không đổi theo).
- `features/catalog-admin/category-templates-editor.tsx` (`/admin/categories/[id]`, nút "Mẫu" ở bảng danh mục) — tích mẫu tùy chọn gợi ý (lưu ngay); danh sách thông số sửa tại chỗ (cấp sản phẩm / phiên bản, bắt buộc, lên / xuống, bỏ) rồi Lưu / Hoàn tác.
- `features/catalog-admin/product-specs-editor.tsx` (trang sản phẩm) — sửa / xóa giá trị thông số, thêm thông số từ thư viện, đánh dấu + cảnh báo thông số bắt buộc của danh mục còn thiếu.
- `features/catalog-admin/addon-rules.ts` — enum + nhãn add-on (cách chọn, tính phí, ảnh hưởng đóng gói); `emptyAddOnForm` / `addOnToForm` / `addOnPayload` (form ↔ DTO: chỉ gửi ô đúng loại, giới hạn mỗi kiện chỉ khi "thay quy cách"); `validateAddOnForm` chặn lỗi nhập hiển nhiên, luật đầy đủ để backend báo.
- `features/catalog-admin/addon-api.ts` — `useAddOns({ productId | categoryId })` (kể cả đang tắt), `useAddOnMutations` (lưu / bật-tắt / xóa — đã có trong giỏ / đơn → 409, gợi ý tắt), `useAddOnExclusions(productId)` (add-on dùng chung của danh mục bị tắt cho sản phẩm, PUT thay cả danh sách).
- `features/catalog-admin/addon-manager.tsx` — `/admin/addons`: bảng (phạm vi, cách chọn, giá / khoảng giá lựa chọn, tính phí, nhãn không hoàn tiền / đóng gói) + form (phạm vi danh mục hoặc mã sản phẩm, lựa chọn có giá riêng — lựa chọn đã lưu chỉ tắt, không xóa; vật tư + đóng gói trong mục mở rộng). `ProductAddOns` trên trang sản phẩm: add-on riêng + tích bỏ add-on dùng chung của danh mục.

### Quản trị: đơn hàng (Admin)
- `features/orders-admin/admin-order-filters.ts` — URL `?q=&status=&payment=&from=&to=&page=` ↔ `AdminOrderQuery` (enum lạ / ngày sai bị bỏ; trạng thái 0 "chờ xác nhận" vẫn ghi lên URL).
- `features/orders-admin/admin-orders-api.ts` — `useAdminOrders(query)` (ngày theo giờ trình duyệt → mốc UTC đầu / cuối ngày), `useAdminOrder(id)` (`GET api/admin/orders/{id}`), `useOrderAudit(id)`, `useConfirmOrder()`, `useCancelRequests()`, `useCancelRejectReasons()`, `useCancelRequestAction()` (duyệt / từ chối có lý do / hủy vận đơn — gọi hãng thật). Kiểu đơn dùng chung với `features/orders`.
- `features/orders-admin/audit-labels.ts` — `auditFieldLabel(field)`, `auditValueText(field, value)`: tên trường của nhật ký đơn → nhãn, tiền → định dạng, trạng thái tiếng Anh → nhãn (`OrderStatus` / `PaymentStatus`); trường lạ giữ nguyên.
- `features/orders-admin/admin-order-list.tsx` (`/admin/orders`) — tìm mã đơn / tên / SĐT người nhận, lọc trạng thái đơn + thanh toán + ngày, nhãn "Tại cửa hàng", nút Xác nhận trên dòng đơn đang chờ.
- `features/orders-admin/admin-order-detail.tsx` (`/admin/orders/[id]`) — sản phẩm + tiền, người nhận + nút tài khoản khách, thanh toán, kiện giao + hành trình, yêu cầu hủy của đơn, lịch sử thay đổi; đơn đang chờ có nút xác nhận.
- `features/orders-admin/cancel-request-review.tsx` (`/admin/cancel-requests`) — tab Cần xử lý / Tất cả; mỗi yêu cầu: lý do khách, Duyệt (xác nhận tại chỗ), Hủy vận đơn (xác nhận tại chỗ, kết quả từng kiện), Từ chối (mẫu lý do và / hoặc tự nhập, khách thấy).

### Quản trị: kho, tồn kho, đóng gói, giao hàng
- `components/common/map-preview.tsx` — `MapPreview latitude longitude title` bản đồ OSM nhúng (dùng chung form địa chỉ khách + form kho).
- `lib/api/form.ts` ✏️ `sendForm(method, path, form)` (POST / PUT multipart qua BFF), `postForm`, `toFormData(values)` (bỏ null / undefined).
- `features/warehouses/warehouse-rules.ts` — `needsLocation(existing, address)` (kho mới / đổi địa chỉ / chưa có toạ độ → phải tìm lại vị trí), `parseCoordinate(text, lat|lng)`, `WAREHOUSE_PHONE`.
- `features/warehouses/warehouse-api.ts` + `warehouse-manager.tsx` (`/admin/warehouses`) — danh sách kho (địa chỉ, SĐT, hoạt động, nhận đơn online, thiếu toạ độ), form (tỉnh / phường, tìm vị trí → token, sửa toạ độ tay + bản đồ), phân công nhân viên (mã tài khoản có vai trò Warehouse).
- `features/inventory/inventory-api.ts` + `inventory-view.tsx` (`/admin/inventory`) — chọn kho, bảng tồn (có / giữ / còn bán / hết hạn), lọc SKU / tên; Nhập hàng: tra mã (`api/warehouse/variants/lookup`) → số lượng, nguồn (chỉ nguồn nhập tay được; PO / mua nhanh / điều chuyển có phiếu riêng), ghi chú, giá nhập; Điều chỉnh: +/− (không dưới số đang giữ), mẫu lý do `InventoryAdjust` và / hoặc tự nhập (≤ 100).
- `features/fulfillment/packing-status.ts` — nhãn trạng thái kho / kiện giao / nhãn, `QUEUE_TABS`, `shipmentEditable`, `canBuyLabel`.
- `features/fulfillment/packing-api.ts` — `useWarehouseQueue`, `usePackingDetail`, `useShipment`, `usePackingAction` (tạo kiện giao, thêm / xóa kiện hàng, quét, đặt lại quét, kích thước thật, xác nhận, lấy giá, chọn giá, mua nhãn, đối soát).
- `features/fulfillment/warehouse-queue.tsx` (`/admin/fulfillment`, Admin + Warehouse) và `packing-view.tsx` (`/admin/fulfillment/[orderId]/[warehouseId]`) — chi tiết ở `backend/docs/modules/fulfillment-packing.md`. Mua nhãn có bước xác nhận (tạo vận đơn thật, có phí).
- 🆕 `features/fulfillment/shipment-label-panel.tsx` — `ShipmentLabelPanel shipmentId shipment pending run`: lấy giá → chọn → mua nhãn (xác nhận tại chỗ), đối soát khi lần mua trước chưa rõ; tách từ `packing-view` để trang đổi / trả dùng chung (cùng endpoint packing theo `shipmentId`). `PackingRun` = kiểu hàm chạy thao tác.
- `features/shipping-config/*` (`/admin/shipping`) — giới hạn kiện thường / cồng kềnh, phương thức + hãng theo kho (mã shop ở hãng).
- `features/catalog-admin/packaging-spec-editor.tsx` (trang sản phẩm) — quy cách 1 đơn vị chung + riêng từng phiên bản; 404 = chưa có; gửi multipart.

### Quản trị: đổi / trả (Admin + Warehouse)
- `features/after-sales-admin/after-sale-admin-rules.ts` — luật hiển thị thuần (có test): `ADMIN_AFTER_SALE_TABS` + `tabStatuses(key)` → `?Statuses=`; `adminAfterSaleActions(input)` → nút theo bước (duyệt / vận đơn trả / bàn giao / nhận / đóng / kiểm hàng / hàng đổi / báo phí + gửi trả lại / hoàn add-on / ghi bù hoàn); `canVoidLabel`; nhãn mục đích vận đơn + khoản thu, lý do kiểm hàng không đạt, giới hạn chữ theo DTO.
- `features/after-sales-admin/after-sale-admin-filters.ts` — URL `?tab=&type=&q=&page=` ↔ bộ lọc (tab mặc định Chờ duyệt, giá trị lạ bỏ).
- `features/after-sales-admin/after-sales-admin-api.ts` — `useAdminAfterSales(query)`, `useAdminAfterSale(id)`, `useAdminAfterSaleLogistics(id)`, `useAddOnRefundOptions(id)`, `useReasonTemplates(purpose)`, `useAdminAfterSaleAction(id)` (một mutation cho mọi thao tác; hủy nhãn + báo phí gửi trả gọi hãng thật). Kiểu DTO chung với `features/after-sales`.
- `admin-after-sale-list.tsx` (`/admin/after-sales`) — tab trạng thái, lọc trả / đổi, tìm mã yêu cầu / mã đơn / ghi chú, phân trang.
- `admin-after-sale-detail.tsx` (`/admin/after-sales/[id]`) — hàng (tên / ảnh từ `useAdminOrder`, kho không xem được đơn → mã phiên bản), lý do, địa chỉ, kiểm hàng, duyệt / từ chối (mẫu + lý do khách thấy), ghi bù khoản hoàn; ghép `after-sale-progress.tsx` (mốc bàn giao / nhận / nhập kho + form nhận hàng, kiểm hàng đạt / không đạt, ghi nhận bàn giao, gia hạn, đóng không nhận được hàng), `after-sale-shipments.tsx` (khoản thu, tạo vận đơn hàng đổi / gửi trả lại, từng vận đơn: trạng thái, in / hủy nhãn, `ShipmentLabelPanel`, duyệt phí nhãn vượt giá chốt, sổ chênh lệch), `after-sale-addon-refunds.tsx` (chọn add-on + số tiền, lý do ≤ 400).
- `features/orders-admin/admin-orders-api.ts` ✏️ `useAdminOrder(id, { enabled })`.

### Quản trị: hoàn tiền (Admin)
- `features/refunds-admin/refund-rules.ts` — `ADMIN_REFUND_STATUS`, `REFUND_REASON_LABEL` (đủ lý do 0–13), `REFUND_TABS` + `refundTab(key)`, `refundActions({ status, providerRequestId })` → nút (duyệt / gửi cổng / xác nhận có mã / đối soát / đánh thất bại / hủy); đã gửi cổng có mã lệnh → chỉ đối soát hoặc xác nhận (không đánh thất bại tay, tránh hoàn hai lần).
- `features/refunds-admin/refunds-api.ts` — `useAdminRefunds({ status?, orderId? })` (200 khoản mới nhất), `useRefundEvents(id)`, `useRefundAction(id)`.
- `features/refunds-admin/refund-review.tsx` (`/admin/refunds`) — tab trạng thái + lọc mã đơn (`?tab=&order=`), thẻ từng khoản (tiền hàng / ship, tài khoản nhận, mã tham chiếu, cảnh báo cần kiểm tra, lịch sử); `RefundCards` dùng lại ở chi tiết đơn quản trị (khối Hoàn tiền).
- `features/after-sales/after-sale-rules.ts` ✏️ `exchangeTargetText(item)` → "Tên (SKU) × SL" (thiếu tên → mã phiên bản), dùng ở chi tiết đổi / trả của khách và Admin. `features/orders/order-refunds.tsx` ✏️ nhãn lý do 11–13.

### Quản trị: đối soát thanh toán (Admin)
- `features/payments-admin/reconciliation-api.ts` — `useReconcileQueue(reviewOnly)` (`GET api/admin/payments/reconciliation`), `useReconcileNow()` (tiền đơn → `POST …/{orderId}` chạy luật quá hạn; khoản thu đổi / trả → `POST …/after-sale-payments/{paymentId}`), `outcomeText(outcome, reason)` → câu + màu; `providerResultHint(result)` → giải thích lỗi cổng (không ký / chữ ký sai / mất kết nối), dùng ở màn này và màn Hoàn tiền.
- `features/payments-admin/reconciliation-queue.tsx` (`/admin/payments`) — tab Tất cả / Cần kiểm tra; thẻ: đơn, đổi / trả, mục đích, số tiền, hạn, số lần hỏi cổng, lần tới, kết quả gần nhất, nút Đối soát ngay. Không có nút hủy bất chấp.

### Bố cục storefront
- `features/layout/site-header.tsx` — dải thông báo, logo, danh mục từ backend (lỗi → header vẫn hiện), ô tìm kiếm, cụm tài khoản; điện thoại: danh mục cuộn ngang.
- `features/layout/search-box.tsx` — ô tìm kiếm pill → `/products?search=…`.
- `features/layout/site-footer.tsx` — dải thành viên màu nhấn, cột danh mục / hỗ trợ, bản quyền.
- `features/home/*` — `HomeHero` (sản phẩm nổi bật thật), `SectionHeading`, `ServiceBanner` (chỉ nêu tính năng hệ thống có thật).

### Trang
- `app/layout.tsx` — font Be Vietnam Pro (có dấu tiếng Việt, tự host), banner demo, Providers.
- `app/(shop)/layout.tsx` — header + nội dung + footer. `app/(shop)/page.tsx` — trang chủ: hero, danh mục, bán chạy, banner dịch vụ, hàng mới (mỗi khu lỗi riêng → báo lỗi tại khu đó).
- `app/(shop)/products/page.tsx` — danh sách: danh mục, tìm kiếm, sắp xếp, còn hàng, phân trang (đều trên URL).
- `app/(shop)/cart/page.tsx`, `app/(shop)/checkout/page.tsx`, `app/(shop)/checkout/result/page.tsx` — giỏ, thanh toán, kết quả (cần đăng nhập: `proxy.ts` chặn `/cart`, `/checkout`).
- `app/(shop)/products/[id]/page.tsx` — chi tiết: đường dẫn, ảnh, nhãn, chọn phiên bản + thêm vào giỏ, mô tả, sản phẩm cùng danh mục; metadata theo sản phẩm.
- `features/auth/auth-shell.tsx` — `AuthShell eyebrow title description` khung chung các trang ngoài phiên (chia đôi: khối lợi ích tối + nội dung).
- `app/(auth)/login/page.tsx` + `features/auth/login-form.tsx` — đăng nhập (zod + react-hook-form); xong → `next` an toàn (`lib/navigation.ts` chặn open redirect), nhân viên mặc định vào `/admin`; liên kết Quên mật khẩu / Đăng ký (giữ `next`). Đăng nhập vừa hủy yêu cầu xóa tài khoản → dừng lại báo + nút Tiếp tục. Đọc `?notice=&until=` → thông báo sau khi gửi yêu cầu xóa.
- `features/auth/password-rules.ts` — một chỗ cho luật mật khẩu mới (khớp backend: 7–100 ký tự, thường + hoa + số + ký tự đặc biệt): `newPasswordSchema`, `PASSWORD_HINT`, `NEW_PASSWORD_FIELDS` + `PASSWORDS_MATCH` (ô nhập lại, lỗi gắn vào ô xác nhận).
- `features/auth/account-security-api.ts` — `registerAccount`, `requestPasswordReset`, `resetPassword`, `submitEmailToken(action, token)` (xác thực email / xác nhận / hủy đổi email), `changePassword`, `useResendVerification`, `useRequestEmailChange`.
- `app/(auth)/register` + `register-form.tsx` — đăng ký → tự đăng nhập → `next` (mặc định `/account`); trùng tên / email (409) hiện đầu form.
- `app/(auth)/forgot-password` + `forgot-password-form.tsx` — ⚙️ thông báo giống nhau dù email có tài khoản hay không (không dò được email đã đăng ký).
- `app/(auth)/reset-password` + `reset-password-form.tsx` — đặt mật khẩu mới từ `?token=`; xong → mời đăng nhập lại (mọi phiên cũ đã hết hiệu lực).
- `app/(auth)/verify-email`, `confirm-email-change`, `cancel-email-change` + `email-token-confirmation.tsx` — ⚙️ mở trang là gửi token **một lần** (ref chặn gửi hai lần ở dev); xác nhận / hủy đổi email làm mọi phiên hết hiệu lực → xóa cookie ở máy này, nút "Đăng nhập lại".
- `features/auth/account-menu.tsx` — cụm biểu tượng header: Tài khoản (hoặc Đăng nhập) / Yêu thích / Giỏ hàng, + Quản trị cho nhân viên, Đăng xuất.
- `app/admin/layout.tsx` — khung quản trị (thanh bên tối, thanh trên sáng); `features/admin/admin-user-menu.tsx` người dùng + vai trò + về cửa hàng + đăng xuất; `StaffGate` (server, trong Suspense) chặn người không phải nhân viên.
- `features/admin/admin-nav.ts` — menu quản trị khai báo một chỗ (thêm màn hình = thêm một dòng, kèm vai trò thấy được); `admin-sidebar.tsx` render.

## 4. Quy ước
- Thêm màn hình: route trong `app/` + component trong `features/<module>/` + mục trong `ADMIN_NAV` (nếu là quản trị) + test.
- Trạng thái enum của backend (số): khai báo một `StatusMap` trong `features/<module>/` và dùng `StatusBadge`; không viết nhãn rải rác.
- Tiền: luôn `Money` / `formatMoney` (VND không phần lẻ). Thời gian: backend trả UTC có `Z`, hiển thị bằng `formatDateTime`.
- Lỗi: luôn qua `ApiError`; form gọi `applyServerErrors` trước, còn lại hiện `Alert`.
- Đọc cookie / searchParams trong component server phải nằm trong `<Suspense>` (Cache Components); client component dùng `usePathname` / `useSearchParams` trong layout cũng vậy (route động mới lộ lỗi, chỉ ở `next build`).

## 5. Kiểm tra
- `npm test`: 133 test — luật kho / đóng gói, form multipart, bộ lọc + nhãn nhật ký đơn quản trị, form / payload add-on, giá trị thông số, form / payload / thông số / bộ lọc sản phẩm quản trị, option + phiên bản, form tải ảnh, slug, khung quản lý catalog, trạng thái / bộ lọc URL / vai trò của màn quản trị người dùng, chọn add-on, chat (gộp trang, form gửi), liên kết thông báo, tóm tắt sao, form bình luận, số điểm dùng được, hạng / hạn voucher, đổi / trả (luật + form data), thông tin xuất hóa đơn, thông báo xóa tài khoản (URL ↔ nội dung), wishlist, nút biểu tượng đang chờ, luật mật khẩu, gắn lỗi form (đổi tên field), hành động theo trạng thái đơn, tiến trình, trạng thái thanh toán, định dạng địa chỉ, lỗi API, token, điều hướng, định dạng tiền, FormField, Button, ảnh sản phẩm, tham số catalog, bộ lọc URL, phân trang, chọn phiên bản.
- Đã thử trên trình duyệt (2026-11-03, backend tắt): trang chủ, `/admin` → `/login?next=/admin`, validate form, backend không chạy → "Không kết nối được máy chủ". BFF: POST không Origin / Origin lạ → 403, ngoài `/api` → 404.
- Đã thử với backend thật (2026-11-03): OpenAPI 618 đường dẫn → `schema.d.ts`, typecheck xanh. Đăng nhập `admin` (Admin) và `customer02` (Customer) qua BFF: 200, cookie `shop_session` là httpOnly, body không chứa token; `/bff/auth/session` trả đúng người; `/bff/api/User/me` 200 (token được gắn); đăng xuất 204 → `/bff/api/User/me` 401.
- ~~Ghi nhận phía backend: `GET api/User/me` trả `roles: []`~~ → đã sửa ở backend 2026-11-04 (hồ sơ dùng chung phép chiếu với danh sách user). Frontend vẫn lấy vai trò từ claim của token.
- Đã thử với backend thật (2026-11-03, giao diện mới): trang chủ / danh sách / chi tiết đọc dữ liệu thật; lọc danh mục + giá giảm dần đúng thứ tự; trang 2; chọn "Xanh" → tự sang 256GB, giá 20.990.000 ₫; khách chưa đăng nhập bấm thêm vào giỏ → `/login?next=/products/1`; `customer02` thêm biến thể 2 qua BFF → giỏ có 1 dòng (đã xóa lại); `/admin` với phiên admin → 200.
- Ghi nhận phía backend (chưa sửa): ảnh demo dùng `placehold.co`; các endpoint catalog trả `IActionResult` nên OpenAPI thiếu kiểu (nên thêm `ProducesResponseType`).
- Đã thử với backend thật (2026-11-03, giỏ + checkout): giỏ hiện đúng 2 dòng, tăng số lượng (PUT 204), bỏ chọn dòng → tạm tính đổi; "Thanh toán" → tạo phiên → URL `?session=`; phiên có địa chỉ mặc định, phí ship chia theo sản phẩm (13.436 + 7.464 = 20.900 ₫ = tổng phí); đổi cách giao → phiên tính lại; mã sai → "Mã giảm giá không tồn tại." dưới ô nhập; `/checkout/result?order=999999` → "Không tìm thấy đơn hàng này."; tham số VNPay giả (`vnp_ResponseCode=00`, chữ ký sai) → "Không xác minh được kết quả thanh toán".
- Chưa thử: bấm đặt hàng thật + thanh toán VNPay sandbox (cần cho phép tạo đơn trên DB dev), luồng thêm địa chỉ qua giao diện (địa chỉ test được tạo bằng API).
- Cấu hình cần cho luồng thật: `VnPay:ReturnUrl` của backend phải trỏ về `<APP_ORIGIN>/checkout/result` (hiện trỏ tới backend qua ngrok); IPN vẫn cần URL công khai tới backend.
- Tài khoản / đơn hàng (2026-11-03): typecheck + lint + test xanh; qua BFF với `customer02`: `User/me` 200 đúng các field dùng, `UserAddress` 1 địa chỉ, `Order/me` và `CancelRequest/me` rỗng, đơn không tồn tại 404 "Không tìm thấy đơn hàng này.". Đã xem bằng mắt sau khi user tự đăng nhập `customer02` (tổng quan, sổ địa chỉ, danh sách đơn rỗng, đơn không tồn tại, `/admin` với khách → thông báo không có quyền); **chưa thử với đơn thật** (khách demo chưa có đơn): kiểu dữ liệu đơn / hành trình lấy theo DTO backend, cần kiểm lại khi có đơn. Lưu ý: `ShipmentTrackingEvents/{orderId}` trả thẳng entity — cần xem JSON thật có bị vòng tham chiếu không.
- Sửa sau khi xem (2026-11-03): đọc phiên chỉ lúc có request (`connection()` trước khi kiểm hạn token, Next cấm `Date.now()` khi prerender); `/admin` hiện thông báo thay vì redirect giữa lúc render (bản dev vẫn cảnh báo "segment was dropped" khi người không phải nhân viên mở `/admin` — đúng ý đồ); ngày rỗng của C# `0001-01-01` hiện "—" (`lib/format.ts` `toDate`); dải thành viên ở footer theo phiên (`features/layout/member-cta.tsx`).
- Mẹo dev: lỗi "X is not a function" ở server sau khi vừa thêm export mới thường là cache của dev server → khởi động lại `npm run dev`.
- Tài khoản (2026-11-04, backend dev gửi mail chỉ ghi log `backend-http-logmail`, `Email:FrontendBaseUrl=http://localhost:3000`): đăng ký (lỗi validate từng ô, trùng tên 409, tạo tài khoản test → tự đăng nhập → `/account`); xác thực email (liên kết cũ sau khi gửi lại → "không hợp lệ", liên kết mới → đã xác thực, một POST); đổi mật khẩu (sai mật khẩu hiện tại → báo lỗi; đúng → phiên vẫn dùng được); quên → đặt lại mật khẩu → đăng nhập bằng mật khẩu mới 200; đổi email → xác nhận → phiên bị đăng xuất, trang mời đăng nhập lại. Phát hiện + sửa 2 lỗi backend: `User/me` thiếu trường xác thực / ngày tạo / vai trò, đăng ký không gán ngày tạo.
- Cấu hình: liên kết trong email lấy từ `Email:FrontendBaseUrl` của backend (mặc định cũ `http://localhost:5173`) → đặt `http://localhost:3000` khi chạy cùng frontend này.
- Đã rõ (2026-11-04): bản form / trang bị ẩn trong DOM là trang đã xem trước đó được Next giữ lại (ẩn) để quay lại nhanh, không phải lỗi. Hệ quả bảo mật đã xử lý: đăng xuất tải lại hẳn trang (`signOut`).
- Xóa tài khoản + wishlist (2026-11-04, tài khoản test `fe_reg_check1`): tim ở `/products/1` → "Đã yêu thích", `/account/wishlist` hiện sản phẩm (giá "Từ …"), bỏ → trạng thái rỗng; xóa tài khoản: thiếu ô xác nhận → báo lỗi, gửi → đăng xuất + trang đăng nhập báo ngày xóa (cửa hàng đặt chờ 30 ngày); đăng nhập lại qua form → "Đã hủy yêu cầu xóa tài khoản" + Tiếp tục về `next`, backend `deletionScheduledAt` = null; Đăng xuất ở header → không còn ô mật khẩu / giá trị đã gõ trong DOM.
- Lỗi dev đã gặp: sau khi sửa menu, server dev trả HTML cũ → lỗi hydration; khởi động lại `npm run dev` là hết.
- Hồ sơ (2026-11-04): backend thêm `PATCH api/User/me` (họ tên). Thử: lưu "  Khách   Thử  Nghiệm " → backend chuẩn hóa "Khách Thử Nghiệm"; gắn SĐT test bằng OTP (backend `Otp:Provider=Log`, mã lấy trong log): mã sai → "Mã OTP không đúng hoặc đã hết hạn.", mã đúng → "Đã xác minh". Ảnh đại diện chưa làm (backend chưa có API tải ảnh đại diện).
- Đổi / trả (2026-11-04): typecheck + lint + 67 test. Thử với backend thật (tài khoản test chưa có đơn đã giao): danh sách rỗng đúng dạng `PagedResult`; yêu cầu của người khác → 404 / 403 hiện đúng thông báo; đơn không tồn tại → "Không tìm thấy đơn hàng này."; multipart qua BFF bind đúng (đơn của người khác → 403 trước khi ghi gì). **Chưa thử trọn** luồng tạo yêu cầu / thanh toán / tự gửi với đơn thật (cần một đơn đã giao của tài khoản test).
- Hoàn tiền + hóa đơn (2026-11-04): backend thêm `GET api/Order/me/{id}/refunds`. Thử: thông tin xuất hóa đơn mặc định — công ty bỏ trống → báo 3 ô; lưu MST test → backend trả đúng; tải lại hiện lại; "Bỏ mặc định" → 204, form trống. Đơn của người khác: refunds `[]`, invoice 404 "chưa có", invoice-info 404. Khối trong chi tiết đơn **chưa thử với đơn thật**.
- Ví voucher, thành viên, checkout mở rộng (2026-11-04): `/account/vouchers` (tab dùng được / đã dùng, chép mã), `/account/loyalty` (hạng, điểm xét hạng, điểm dùng được, tiến độ, các hạng, lịch sử). Thử thật với tài khoản test: thêm địa chỉ **qua form giao diện** (tỉnh → phường → tìm vị trí → xác nhận) lần đầu thành công; checkout: bật bảo hiểm → phí ship 874.500 → 899.500 ₫ + hiện giá trị bảo hiểm, tắt lại; ô điểm / voucher ẩn đúng khi không có. Chưa thử áp voucher / dùng điểm thật (tài khoản test chưa có).
- Add-on (2026-11-04): giỏ hàng có "Thêm dịch vụ kèm theo" từng dòng; dev chưa có add-on nào → hiện "Sản phẩm này không có dịch vụ kèm theo.". Chưa thử chọn / lưu thật (cần Admin tạo add-on).
- Đánh giá (2026-11-04): trang `/products/1` hiện tóm tắt 0 đánh giá, form bình luận; tài khoản test chưa mua → chấm sao "Bạn chưa mua sản phẩm này nên không được đánh giá.", bình luận (multipart) "Bạn cần mua và hoàn tất đơn hàng…" — không ghi gì. Chưa thử luồng của người đã mua (cần đơn hoàn tất).
- Thông báo (2026-11-04): chuông + trang hiện đúng khi rỗng; `GET api/Notification/me/unread-count` trả `{ unread }`. Chưa thử danh sách có dữ liệu thật (tài khoản test chưa có thông báo).
- Chat (2026-11-04): shop dev đang tắt chat → trang hiện "Cửa hàng chưa mở chat" (backend 404). Chưa thử gửi / nhận thật (cần bật `Chat.Enabled` trong cài đặt kinh doanh).
- Quản trị người dùng (2026-11-04): typecheck + lint + 97 test + `next build` xanh. Qua BFF với `admin` (script, mật khẩu demo đọc từ user-secrets, không in ra): danh sách 22 tài khoản đang dùng / 5 trang, lọc locked / pendingDeletion / deleted / all / `Role=Warehouse` / tìm kiếm đúng; `GET api/Role` 8 vai trò; mẫu lý do khóa 5 mẫu; trên tài khoản test `fe_reg_check1` (1021): thêm Warehouse 200 (email đã xác thực) rồi gỡ lại, gỡ vai trò chính → 400 đúng thông báo, khóa không lý do → 400, tự khóa → 400, khóa có lý do 204 → `lockedAt` + `lockReason` có, mở khóa 204 → `lockedAt` null. Chưa xem bằng mắt (cần đăng nhập admin trong trình duyệt), chưa thử đóng tài khoản thật (không hoàn tác).
- Sửa lỗi build có sẵn (2026-11-04): `next build` hỏng ở `/account/returns/[id]` vì menu bên (`usePathname`) nằm ngoài `<Suspense>` — ở route động đó là dữ liệu theo request. Bọc `AccountSidebar` và `AdminSidebar` trong Suspense ở layout. **Sau mỗi màn có route động, chạy `next build`** (dev không báo lỗi này).
- Quản trị catalog (2026-11-04): typecheck + lint + 118 test + `next build` xanh. Qua BFF với `admin` trên bản ghi test tự tạo rồi xóa: danh mục (tạo / sửa / tên rỗng 400 / xóa; danh mục đang có sản phẩm 409 đúng thông báo), thương hiệu (tạo 201 / trùng tên 409 / sửa / xóa 204), tag (tạo / sửa / tắt → Admin vẫn thấy / bật / xóa), sản phẩm (124 sản phẩm, lọc ngừng bán; thiếu giá 400; tạo 201 kèm phiên bản mặc định; sửa; bật / tắt; xóa), option + phiên bản (Màu Đen / Trắng × Size M / L → 4 phiên bản `ZZT-DEN-M`…, gọi lại bỏ qua 4; sửa giá; ngừng bán → Admin thấy `isActive=false`; thêm option khi đã có phiên bản mà thiếu giá trị → 400), ảnh (multipart đúng tên trường: file `.txt` bị backend từ chối trước khi gọi cloud). Phát hiện + sửa ở backend: khách thấy phiên bản đã ngừng bán; 4 endpoint thành công trả câu chữ thường (client JSON báo lỗi dù đã xong) → 204. **Chưa thử**: tải ảnh thật (ghi lên Cloudinary), danh mục có thông số bắt buộc (dev chưa có mẫu), xem bằng mắt (cần đăng nhập admin trong trình duyệt).
- Thông số, mẫu, add-on (2026-11-04): typecheck + lint + 123 test + `next build` xanh. Qua BFF trên danh mục / sản phẩm / thông số / mẫu test tự tạo rồi xóa: gắn mẫu tùy chọn + 2 thông số (1 bắt buộc) cho danh mục → tạo sản phẩm thiếu thông số bắt buộc 400 "Thiếu thông số bắt buộc của danh mục: …", đủ → 201, `displayValue` "5000 mAh"; sửa → "4500 mAh"; thêm thông số chữ; add-on nhập chữ (riêng sản phẩm) + add-on lựa chọn 2 hộp (dùng chung danh mục); thay quy cách mà tính theo dòng → 400 đúng luật; sửa bỏ một lựa chọn → lựa chọn đó bị tắt; tắt add-on dùng chung cho sản phẩm. **Chưa làm**: quy cách đóng gói riêng theo sản phẩm / phiên bản của add-on (`packaging-overrides`), thông số cấp phiên bản (`product-variants/{id}/specifications`). Backend đã sửa sau đó: xóa thông số bắt buộc của danh mục → 400 (màn sửa thông số hiện thông báo backend).
- Quản trị đơn hàng (2026-11-04): backend thêm `GET api/admin/orders/{id}`; OpenAPI sinh lại (620 đường dẫn). Qua BFF (chỉ đọc): 132 đơn / 27 trang; lọc chờ xác nhận (1), đã thanh toán (70), khoảng ngày, tìm theo mã; chi tiết 9115 (chủ đơn, VNPay, vận đơn), đơn lạ 404; nhật ký 7 dòng; hành trình 4 mốc; 8 yêu cầu hủy (đều đã xong); 4 mẫu lý do từ chối; duyệt / từ chối id lạ → 404. **Chưa thử** duyệt / từ chối / hủy vận đơn trên yêu cầu thật (dev không có yêu cầu đang chờ; hủy vận đơn gọi hãng).
- Kho + tồn kho + đóng gói + giao hàng (2026-11-04): typecheck + lint + 133 test + `next build` xanh. Qua BFF: kho test tạo / đổi tên / đổi địa chỉ thiếu vị trí 400 / SĐT sai 400 / xóa; tồn kho 1 (35 dòng, đủ tên sau khi sửa backend), tra mã (SKU chữ thường vẫn khớp), nhập nguồn "Khác" thiếu ghi chú 400, nhập 5 + điều chỉnh về 0 + dưới 0 bị chặn trên sản phẩm test **#5123** (để lại: đã có giao dịch kho nên không xóa được; ngừng bán); hàng đợi rỗng (dev không có đơn đang chờ kho), chi tiết đóng gói + kiện giao đơn 9115; cấu hình giao hàng đọc được, giá trị sai 400, bật GHTK 400 (không đổi cấu hình thật); quy cách đóng gói #5123 (JSON bị bỏ qua → chuyển sang multipart: tạo / trùng 409 / sửa / phiên bản). **Chưa chạy**: xác nhận đóng gói, lấy giá, mua nhãn trên đơn thật.
- Đổi / trả quản trị (2026-11-04): backend thêm lọc `Statuses` cho `GET api/after-sales`; OpenAPI sinh lại. typecheck + lint + 144 test + `next build` xanh. Live (script `backend/tools/live-e2e/live_s15v_admin_after_sales_check.py`, chỉ đọc) **39/39**: 15 yêu cầu trên dev (14 hoàn tất, 1 từ chối), 3 tab cộng lại đủ, lọc loại, tìm theo mã yêu cầu / mã đơn, chi tiết + logistics + add-on + shipment packing của #2015, khách 403, kho xem được nhưng không duyệt được, mã lạ 404, gia hạn 0 ngày / ghi chú ngắn 400. Tên trường JSON khớp kiểu. **Chưa xem bằng mắt** (cần user đăng nhập admin trong pane) và **chưa chạy thao tác ghi** (dev không có yêu cầu đang mở; cần đơn đã giao để tạo yêu cầu mới).
- Hoàn tiền quản trị + tên hàng đổi (2026-11-04): backend thêm tên / SKU hàng đổi sang, giới hạn độ dài thao tác hoàn (400 thay vì 500). typecheck + lint + 151 test + `next build` xanh. Live `backend/tools/live-e2e/live_s15v_admin_refunds_check.py` (chỉ đọc) **32/32**: dev có 10 khoản chờ duyệt, 41 đã hoàn, 1 đã gửi cổng, 1 cổng đã nhận; lọc trạng thái / đơn, lịch sử, khách 403, chữ quá dài 400, mã lạ 404; chi tiết đổi #2013 / #2014 có tên + SKU. **Chưa xem bằng mắt**, chưa chạy thao tác ghi (khoản thật trên dev, cần user quyết).
- Bố cục (2026-11-04, xem bằng mắt với `customer02`, khung 578 px): khu tài khoản tràn ngang 1132 px — lưới không khai cột ở màn hẹp nên cột duy nhất giãn theo menu cuộn ngang. Sửa: `grid-cols-1` (= `minmax(0,1fr)`) cho mọi lưới `lg:grid-cols-[…]` (tài khoản, sản phẩm, giỏ, checkout, banner, chi tiết đơn khách / quản trị) + `min-w-0` cho cột nội dung quản trị. Quét lại 17 trang khách ở 578 px: không tràn, không cảnh báo lỗi. Đối soát thanh toán: dev có 1 khoản (#9123, đổi #2013, 1 500 ₫) kẹt "invalid signature (99)" sau 12 lần — chưa có cách đóng tay (chờ user quyết).
- Xem bằng mắt với `admin` (2026-11-04, khung 578 px): quét 25 trang quản trị. Sửa: tràn ngang ở Đơn hàng / Sản phẩm (nhãn `sr-only` trong tiêu đề bảng là `position:absolute` thoát khỏi khung cuộn → `DataTable` thêm `relative`), Tồn kho / Kho / Dịch vụ kèm theo / danh mục (lưới `xl:`/`md:grid-cols-[…]` thêm `grid-cols-1`); màn đóng gói sập vì mã tiền tệ trống (`lib/format.ts` `formatMoney` chịu được mã trống / sai) + backend bỏ kiện đổi / trả khỏi đóng gói và hành trình đơn; 6 trang chi tiết quản trị đọc `params` ngoài Suspense (lỗi dev "URL data during prerendering") → bọc Suspense trong từng trang; đổi / trả hiện tên kho (`warehouseLabel`) thay vì "Kho #id". Các màn đổi / trả, hoàn tiền, đối soát, chi tiết đơn có khối hoàn tiền: hiển thị đúng với dữ liệu thật.
