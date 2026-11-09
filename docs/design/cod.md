# Thanh toán khi nhận hàng (COD) — thiết kế

Trạng thái: **APPROVED 2026-11-06** (đối soát tự động qua API GHN, hạn mức + chặn khách bom hàng). Tiến độ thực tế ở §4; phí khách trả theo quyết định mới nhất ở §5.

## 0. Hiện trạng (đã kiểm source)
- Đã có: `PaymentMethodType.Cod`, `ICodAvailabilityPolicy` (`Payments:Cod` — quốc gia + hãng có thu hộ; hiện **không hãng nào** → COD tắt), checkout chặn COD khi nhận tại cửa hàng / địa chỉ không hỗ trợ, đơn COD không hết hạn thanh toán, không cho đổi online → COD.
- Thiếu: vận đơn gửi `CodAmount = 0` (`PackingService.Labels`), không có số tiền thu theo kiện, không có đối soát tiền hãng chuyển về, không hạn mức, không theo dõi khách từ chối nhận.
- Giao thất bại / hàng hoàn đã có luồng riêng (design/failed-delivery.md, business rule 54): giao lại / cho hoàn, kho nhận hàng hoàn, Admin chọn cách xử lý tiền.

## 1. GHN cung cấp gì (tài liệu chính thức)
- Tạo đơn: `cod_amount` (VND, GHN giới hạn tối đa theo hợp đồng) — adapter đã có trường `CodAmount`.
- `GET v2/shipping-order/detail` (và `detail-by-client-code`): `cod_amount`, `is_cod_collected`, `cod_collect_date`, `is_cod_transferred`, `cod_transfer_date`, `cod_failed_amount` (tiền thu được khi giao thất bại). Ngày chưa có = `null` hoặc `0001-01-01T00:00:00Z` (xử lý cả hai).
- Nguồn: developer.ghn.vn/en/docs/order/info, api.ghn.vn/home/docs/detail?id=66.

## 2. Thiết kế (theo hướng user chốt)
1. **Bật COD theo cấu hình**: `Payments:Cod:ShippingProviders = ["GHN"]`, `Countries = ["VN"]`; COD chỉ hiện khi **mọi kiện** của đơn đi bằng hãng có thu hộ (đơn tách kho / tách hãng mà có kiện EasyPost → không COD).
2. **Số tiền thu theo kiện** (một luật thuần `CodAmountRules`): mỗi kiện thu = tiền hàng khách thực trả của các dòng trong kiện (`OrderItemPricing.PaidProductAmount`, đã trừ khuyến mãi / voucher / điểm) + phí ship khách trả của kiện đó; tổng mọi kiện = tổng đơn (phần lẻ làm tròn dồn vào kiện cuối). Quà / vật tư add-on = 0. Snapshot `OrderWarehouseShipment.CodAmount` lúc mua vận đơn; vận đơn mua lại (void → mua lại) dùng lại số đã snapshot.
3. **Trạng thái tiền COD theo kiện** (`ShipmentCodStatus`): `Pending` → `Collected` (hãng báo đã thu) → `Transferred` (hãng đã chuyển về, kèm ngày + số tiền) / `Failed` (giao thất bại, `cod_failed_amount` nếu có). Đơn: `PaymentStatus.Paid` khi mọi kiện COD đã `Transferred` đủ tiền; giữa chừng giữ `Unpaid` + hiện "đã thu hộ, chờ hãng chuyển". Vòng đời giao hàng (Delivered → CustomerReceived → Completed) không chờ tiền.
4. **Đối soát tự động** (`CodReconcileWorker`, giống `TrackingReconcileWorker`): kiện COD đã giao mà chưa `Transferred` → gọi `detail` theo lịch (backoff, tối đa N lần / ngày, hãng chỉ đọc); webhook GHN có trường COD thì áp ngay qua cùng đường. Ghi mỗi lần chuyển tiền thành một `PaymentTransaction` (provider = GHN, mã = mã vận đơn, idempotent theo mã vận đơn). Số tiền khác `CodAmount` → cờ "cần kiểm tra" cho Admin (không tự sửa). Quá `Payments.CodTransferOverdueDays` chưa chuyển → nhắc Admin.
5. **Hạn mức + chặn bom hàng**: `Payments.CodMaxOrderAmount` (tổng đơn tối đa được COD, 0 = không giới hạn); khách có ≥ `Payments.CodRefusalLimit` đơn COD bị hoàn vì **khách không nhận** → tắt COD cho khách đó (hiện lý do ở checkout); Admin xem danh sách và mở lại (ghi ai / lý do). "Khách không nhận" do Admin đánh dấu khi xử lý đơn hoàn (DF3 c đã có bước chọn lỗi shop / hãng / khách), không suy từ mã lý do của hãng.
6. **Hoàn tiền đơn COD đã thu** (trả hàng / đổi trả sau khi giao): không có phương thức gốc để hoàn → chuyển khoản qua sổ hoàn tiền + chi hộ hiện có (design/refund-payouts.md), cần STK của khách; trước khi hãng chuyển tiền về vẫn hoàn được (shop chịu dòng tiền).
7. **Tách module**: `Modules/Payments/Cod/` (luật, worker, API Admin), core chỉ gọi qua interface; tắt COD = cấu hình rỗng như hiện nay.

## 3. Quyết định user (2026-11-06) — APPROVED
- **COD1**: hạn mức mặc định 5 000 000 ₫ (`Payments.CodMaxOrderAmount`, Admin sửa; 0 = không giới hạn).
- **COD2**: 2 đơn bị hoàn vì khách không nhận trong 180 ngày → tắt COD cho khách (`Payments.CodRefusalLimit` 2, `Payments.CodRefusalWindowDays` 180); Admin mở lại được.
- **COD3**: mặc định shop chịu phí thu hộ; quyết định mới nhất là shop tự đặt phần cố định + tỷ lệ (§5), thay cho đề xuất `Payments.CodFeePaidBy` / lấy phí báo giá của hãng.
- **COD4**: mỗi kiện thu phần của nó; có kiện đi hãng không thu hộ → đơn không chọn COD.

Bảng đề xuất gốc:

| # | Câu hỏi | ★ |
|---|---|---|
| COD1 | Hạn mức tổng đơn COD mặc định | ★ 5 000 000 ₫ (Admin sửa được; 0 = không giới hạn) |
| COD2 | Số đơn bị bom để tắt COD của khách | ★ 2 đơn trong 180 ngày gần nhất |
| COD3 | Phí thu hộ của GHN | ★ shop chịu (không cộng vào phí ship khách thấy); ghi vào chi phí vận chuyển thực tế |
| COD4 | Đơn tách nhiều kiện | ★ mỗi kiện thu phần của nó (§2.2); không cho COD nếu có kiện đi hãng không thu hộ |

## 4. Kế hoạch làm
Tiến độ: bước 1 ✅ 2026-11-06 (tiền theo **kiện** — mỗi kiện là một đơn GHN, snapshot `Parcel.CodAmount`), bước 2 ✅ (hạn mức, bom hàng, mở lại; chưa có màn Admin). Bước 3 ✅ 2026-11-06 (worker + nguồn GHN chỉ đọc + xác nhận tay + màn Admin `/admin/payments/cod`). Bước 4a ✅ 2026-11-06: hoàn tiền đơn COD — khách / Admin nhập tài khoản nhận, chi hộ có sẵn chuyển. COD3 phí thu hộ khách trả: code + migration + OpenAPI xong, chưa commit — `Payments.CodFeeFixed` + `Payments.CodFeePerMille`, không hoàn khi trả hàng. Kiểm chứng: backend 1355/1355, frontend 293/293, Release build / frontend production build / typecheck / lint đạt. Còn: bật COD ở dev + live GHN staging (tạo đơn có thu hộ cần user duyệt), kiểm tra giao diện COD bằng trình duyệt.

1. `CodAmountRules` + snapshot khi mua vận đơn + `CodAmount` gửi GHN (test harness: đơn 1 kiện / 2 kiện, có voucher + điểm, tổng kiện = tổng đơn).
2. Hạn mức + đếm bom hàng ở checkout / đặt đơn (settings + test).
3. `ShipmentCodStatus` + worker đối soát (GHN detail, fake carrier trong test) + API Admin (danh sách chờ chuyển / lệch tiền / quá hạn) + màn Admin.
4. Hoàn tiền đơn COD qua chi hộ; live check GHN staging (đọc chi tiết đơn có COD — **tạo đơn staging cần user duyệt**).

## 5. Phí thu hộ khách trả (user chốt 2026-11-06)
- Cài đặt `Payments.CodFeeFixed` + `Payments.CodFeePerMille`: phí = cố định + làm tròn(tổng trước phí × ‰ / 1000). Ví dụ 5‰ = 0,5%. Cả hai mặc định 0 = shop chịu; Admin sửa qua cài đặt kinh doanh.
- Chỉ khi chọn COD: checkout hiển thị dòng riêng, tổng thanh toán đã bao gồm phí. Đổi phương thức / voucher / phí giao / điểm thì tính lại theo cùng `CodFeeRules`; hạn mức COD xét tổng trước phí. Ví voucher mô phỏng cả phí mới trên bản sao phiên, không lưu và không gọi hãng lại.
- Đặt đơn kiểm lại phí rồi snapshot vào `Order` và chia theo dòng trả tiền (quà / vật tư không có phí), để tổng tiền hãng thu theo kiện và hóa đơn khớp tổng đơn. Mức phí (cố định + ‰) snapshot lên đơn. Đổi địa chỉ (user 2026-11-06): xét lại điều kiện COD với tổng mới và tính lại phí theo mức đã snapshot; trả hàng không hoàn phí thu hộ.
- Migration `20261106043127_CodFee` đã áp dev ở lượt trước, thông tin backup ở `migration-plan.md`. Phần tiếp tục không chạy lại migration hoặc bật COD cho dev.
