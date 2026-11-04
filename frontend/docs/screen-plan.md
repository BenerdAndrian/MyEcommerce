# Kế hoạch màn hình (phạm vi bán hàng online)

Quyết định của user (2026-11-03): frontend phủ **toàn bộ phần bán hàng online** (storefront + quản trị), chuẩn production.
Ngoài phạm vi (module tùy chọn, làm sau nếu cần): POS, DineIn, FoodService, Kitchen, Procurement, Stores.
Mỗi bước là một luồng hoàn chỉnh, demo được ngay; trạng thái: ⬜ chưa làm · 🟨 đang làm · ✅ xong.

| # | Luồng | Storefront (khách) | Quản trị | API chính (controller) | Trạng thái |
|---|---|---|---|---|---|
| 0 | Nền móng | Khung trang, đăng nhập | Khung + chặn vai trò | Auth | ✅ (đăng nhập thật qua BFF đã thử) |
| 1 | Tài khoản | Đăng ký, xác thực email, quên / đặt lại mật khẩu, hồ sơ, đổi mật khẩu / email, sổ địa chỉ, xóa tài khoản | Người dùng, khóa / mở, vai trò | Auth, User, UserAddress, Role, Location | 🟨 tổng quan, sổ địa chỉ, đăng ký, xác thực email, quên / đặt lại / đổi mật khẩu, đổi email, xóa tài khoản, hồ sơ (họ tên, SĐT qua OTP) xong; ảnh đại diện (backend chưa có API); quản trị: danh sách (tìm / lọc trạng thái + vai trò), chi tiết, khóa / mở khóa, thêm / gỡ vai trò, đóng tài khoản xong (API qua BFF đã thử; xem bằng mắt chưa) |
| 2 | Catalog | Danh sách (lọc / tìm / phân trang), chi tiết, biến thể, thuộc tính, ảnh | Sản phẩm, biến thể, option, thuộc tính, danh mục, thương hiệu, tag, ảnh, add-on | Product, ProductVariant, ProductOption, OptionValue, Attribute, Category, Brand, Tag, ProductImage, ProductAddOn | 🟨 storefront xong (trang chủ, danh sách, chi tiết); quản trị: danh mục, thương hiệu, tag, sản phẩm (danh sách / tạo kèm thông số bắt buộc của danh mục / sửa / bật-tắt / xóa), option + phiên bản (sinh theo tổ hợp), ảnh, gắn tag xong (API qua BFF đã thử; tải ảnh thật chưa thử — cần ghi lên Cloudinary); chưa: thư viện thông số + mẫu option / thông số theo danh mục, sửa thông số của sản phẩm, add-on |
| 3 | Giỏ + checkout | Giỏ hàng, wishlist, checkout (địa chỉ, phí ship, voucher / coupon, xem trước giá), đặt đơn | — | Cart, Wishlist, Checkout, Voucher, Coupon | 🟨 giỏ, checkout (địa chỉ, cách giao, thanh toán, mã giảm giá, ghi chú), đặt đơn, wishlist (nút tim + trang Yêu thích), chọn voucher từ ví, dùng điểm thưởng, bảo hiểm vận chuyển, dịch vụ kèm theo (add-on) từng dòng giỏ xong (add-on chưa thử với dữ liệu thật) |
| 4 | Thanh toán | VNPay (chuyển tới cổng, trang kết quả chỉ đọc trạng thái từ backend, không tin redirect) | Đối soát thanh toán | Payment, VnPay, PaymentReconciliation | 🟨 chuyển VNPay + trang kết quả (đọc theo DB) xong; đối soát quản trị chưa |
| 5 | Đơn hàng | Đơn của tôi, chi tiết, theo dõi vận chuyển, hủy / yêu cầu hủy, xác nhận đã nhận, hóa đơn | Danh sách đơn, chi tiết, xác nhận / hủy, yêu cầu hủy, lịch sử | Order, CancelRequest, SalesInvoice (khách) | 🟨 khách: danh sách, chi tiết, hành trình, hủy / yêu cầu hủy, đã nhận, thanh toán lại, hóa đơn điện tử (khai người mua theo đơn + mặc định, xem hóa đơn đã phát hành) xong (chưa thử với đơn thật); quản trị chưa |
| 6 | Kho + giao hàng | — | Đơn theo kho, đóng gói, mua nhãn (GHN / EasyPost), vận đơn, tồn kho, kho, cấu hình ship, quy cách đóng gói | WarehouseOrders, Parcel, Shipment, Inventory, Warehouse, ShippingConfig, PackagingSpec | ⬜ |
| 7 | Sau bán | Yêu cầu đổi / trả, gửi hàng trả, thanh toán phí (nếu có) | Duyệt, nhận hàng, kiểm hàng, gửi hàng thay thế / gửi lại | AfterSales, AfterSaleAddOn | 🟨 khách: gửi yêu cầu (trả / đổi, ảnh, cách gửi, địa chỉ), danh sách, chi tiết (vận đơn, khoản thu + VNPay, khai mã tự gửi, hủy) xong — chưa thử với đơn đã giao thật; quản trị chưa |
| 8 | Hoàn tiền | Trạng thái hoàn tiền trong đơn | Nghĩa vụ hoàn tiền: duyệt, gửi cổng, xác nhận có mã tham chiếu | PaymentRefund | 🟨 khách: khối Hoàn tiền trong chi tiết đơn (backend thêm API chỉ đọc) xong; quản trị chưa |
| 9 | Khuyến mãi | Voucher của tôi, hạng thành viên / điểm | Chương trình (campaign), khuyến mãi, voucher, coupon, hạng | Campaign, Promotion, Voucher, Coupon, Ranking | 🟨 khách: ví voucher + trang thành viên xong; quản trị chưa |
| 10 | Đánh giá | Viết / xem đánh giá, bình luận (chỉ người đã mua) | Kiểm duyệt, báo cáo vi phạm | Rating, Comment, Report | 🟨 khách: sao + bình luận + trả lời + ảnh + thích ở trang sản phẩm xong (chưa thử với người đã mua); quản trị chưa |
| 11 | Thông báo + chat | Chuông thông báo (SignalR), chat với shop | Hộp chat nhân viên | Notification, Chat | 🟨 chuông + trang thông báo (hỏi lại 60 s), chat của khách (hỏi lại 8 s, ảnh, ngữ cảnh đơn) xong; realtime + hộp chat nhân viên chưa |
| 12 | Báo cáo + cấu hình | — | Thống kê doanh thu, hóa đơn điện tử, cài đặt kinh doanh, tỷ giá | Statistics, SalesInvoices, Settings, ExchangeRate | ⬜ |

Mỗi bước: kiểu từ OpenAPI → component trong `features/<module>/` → trang → test component + thử trên trình duyệt với backend thật → cập nhật `architecture.md` §3 và bảng này.

Giao diện theo thiết kế tham khảo (cửa hàng giày) nhưng chuyển sang nhiều ngành hàng: danh mục, sản phẩm nổi bật, nhãn đều lấy từ backend; không dùng số liệu hay chính sách viết cứng.
