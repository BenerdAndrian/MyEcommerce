# Giao hàng thất bại → giao lại / hoàn về shop — đề xuất

Phát hiện khi live test 2026-10-31 (GHN staging `LYLN6T`, đơn 7106 → `return`). Trạng thái: **đã sửa phần trạng thái + thông báo; DF1–DF6 duyệt ★ và đã triển khai (2026-11-01, business rule 54)**.

## 0. Hiện trạng (đã kiểm source + live)
- GHN `delivery_fail / waiting_to_return / return / return_transporting / returning` → `ShipmentStatus.DeliveryFailed` → kiện DeliveryFailed; `returned` → kiện Returned. Kiện rời kho lần đầu (kể cả nhảy thẳng sang return) đã trừ tồn đúng một lần.
- **Đã sửa (2026-10-31)**: thiếu trạng thái "giao thất bại" ở kho / đơn → đơn bị tính thành `Packing` và khách vẫn gửi được yêu cầu hủy (hủy sẽ nhả tồn trong khi hàng đang ở hãng). Nay: `OrderWarehouseStatus` / `OrderFulfillmentStatus.DeliveryFailed`, chặn hủy, báo khách "Giao hàng chưa thành công…" + báo kho / Admin. Hãng giao lại thành công → Delivered như thường.
- **Còn thiếu**: hàng về tới shop (`returned`) → không nhập lại tồn, không hoàn tiền, đơn không có kết cục; shop không có nút "yêu cầu hãng giao lại" (GHN `switch-status/storing`) hay "cho hoàn" (`switch-status/return`).

## 1. Quyết định cần user
| # | Câu hỏi | Phương án | ★ Khuyến nghị |
|---|---|---|---|
| DF1 | Shop thao tác với hãng | (a) nút "giao lại" / "cho hoàn" gọi API hãng qua `IShippingProvider` (b) làm ở cổng GHN | ★ (a) — thêm vào provider (GHN: `switch-status/storing`, `switch-status/return`), ghi ai bấm + lý do |
| DF2 | Hàng hoàn về shop | (a) kho bấm "đã nhận hàng hoàn" rồi mới nhập tồn (b) tự nhập khi hãng báo `returned` | ★ (a) — giống nhận hàng trả after-sale: đếm thực nhận, hàng hỏng thì ghi hỏng (write-off), không nhập |
| DF3 | Tiền của khách (đơn đã trả trước) | (a) hoàn toàn bộ (b) hoàn tiền hàng, giữ phí ship (c) Admin chọn từng đơn | ★ (c) với mặc định: lỗi shop / hãng → hoàn toàn bộ; khách không nhận hàng → hoàn tiền hàng trừ phí ship đi + phí hoàn (theo setting); qua sổ hoàn tiền hiện có |
| DF4 | Kết cục đơn | `Returned` (đã có) khi mọi kiện đã về + đã quyết tiền | ★ đồng ý; khuyến mại / voucher / điểm xử lý như hủy sau thanh toán (một quy tắc) |
| DF5 | Giao lại có tính phí | (a) không (b) theo phí hãng | ★ (a) mặc định; phí hãng ghi vào chi phí vận chuyển thực tế |
| DF6 | Hạn xử lý | đơn giao thất bại quá N ngày chưa ai xử lý → nhắc Admin | ★ setting `Shipping.FailedDeliveryReminderHours` (24) |
