# Hóa đơn điện tử dùng chung (I2) — APPROVED 2026-10-27 (quyết định ở §5)

Yêu cầu của user (2026-10-27): **một** module hóa đơn cho mọi ngành (bán lẻ, quán ăn, thời trang…), kiến trúc dùng chung
cho toàn hệ thống, **cấu hình và quy trình phát hành theo từng shop**; tích hợp một hay nhiều nhà cung cấp qua adapter
(giai đoạn đầu một nhà cung cấp); dễ đưa vào các gói trả phí; dễ cập nhật khi quy định đổi. Không xây riêng cho từng ngành.

## 1. Đang có (kiểm source 2026-10-27, `Modules/Invoices/`, `docs/modules/invoices.md`)
| Có | Ghi chú |
|---|---|
| `IEInvoiceProvider` (Issue / FindByReference / Cancel) + `FakeEInvoiceProvider` (chỉ Development) | điểm mở rộng adapter đã đúng hướng |
| `SalesInvoice` (trạng thái, số / ký hiệu / mã tra cứu, người mua, dòng hàng JSON, VAT snapshot, retry + khóa) | một hóa đơn gốc / đơn |
| Worker phát hành: claim có điều kiện, hỏi lại theo mã tham chiếu trước khi phát hành lần 2, backoff, lỗi dữ liệu → kế toán | kỹ thuật an toàn đã có |
| Người mua cá nhân / doanh nghiệp, hồ sơ mặc định của khách | P6b |
| Thời điểm: khi đơn **Delivered** (sự kiện `OrderStatusChanged`) | ⚠️ đơn POS được tạo thẳng ở Delivered (không có sự kiện đổi trạng thái) → **hiện không tạo hóa đơn cho đơn tại quầy** |

Thiếu so với yêu cầu: chọn nhà cung cấp chỉ bằng `EInvoice:Provider` toàn hệ thống; một VAT cho mọi hàng; không có
ký hiệu / mẫu hóa đơn theo cửa hàng; không có "khởi tạo từ máy tính tiền"; quy trình phát hành cố định một kiểu.

## 2. Kiến trúc đề xuất
- **Lõi hóa đơn (dùng chung, không phụ thuộc ngành)**: `SalesInvoice` + dòng hàng chuẩn (tên, ĐVT, SL, đơn giá, chiết
  khấu, thuế suất, tiền thuế) dựng từ đơn hàng qua **một** bộ dựng (`InvoiceDraftBuilder`). Ngành khác nhau chỉ khác dữ
  liệu (tên hàng, ĐVT, thuế suất theo nhóm hàng), không khác code.
- **Hồ sơ phát hành theo shop / cửa hàng** (`InvoiceIssuerProfile`, Admin sửa): MST người bán, tên, địa chỉ, nhà cung
  cấp (mã adapter), tài khoản / khóa nhà cung cấp (tham chiếu secret, không lưu khóa trong DB), mẫu số + ký hiệu, loại
  hóa đơn (thường / **khởi tạo từ máy tính tiền**), quy trình (`IssueTiming`: khi giao hàng / ngay khi bán tại quầy /
  khi khách yêu cầu / gom cuối ngày), thuế suất mặc định. Mặc định một hồ sơ cho shop; cửa hàng (POS) có thể dùng hồ sơ
  riêng (ký hiệu máy tính tiền của chi nhánh).
- **Quy trình theo kênh qua luật**: `InvoiceIssuePolicy` (thuần) quyết định đơn nào cần hóa đơn, lúc nào, với hồ sơ nào
  (online: khi Delivered như hiện nay; POS: theo hồ sơ cửa hàng — thường là ngay khi bán). Thêm kênh / quy trình = thêm
  giá trị cấu hình, không sửa service.
- **Adapter nhà cung cấp**: giữ `IEInvoiceProvider`, thêm `IEInvoiceProviderRegistry` chọn adapter theo mã trong hồ sơ
  (giống `IShippingProvider` / `IPaymentProvider`); mỗi adapter tự map sang API của nhà cung cấp, tự kiểm giới hạn của họ.
- **Thuế suất**: `TaxCategory` gắn danh mục / sản phẩm (0 %, 5 %, 8 %, 10 %, không chịu thuế…), snapshot lên dòng hóa
  đơn. Quy định đổi (vd. giảm thuế tạm thời) = đổi bảng thuế / setting có hiệu lực từ ngày, không đổi code.
- **Gói trả phí**: module `Invoices` bật / tắt theo gói (`AddInvoicesModule()`); tắt → đơn không tạo hóa đơn, không
  worker, không endpoint (productization §3).

## 3. Quyết định cần user
| # | Câu hỏi | Phương án | ★ Đề xuất |
|---|---|---|---|
| E1 | Nhà cung cấp đầu tiên | MISA meInvoice (có tài liệu API cho nhà phát triển, có hóa đơn từ máy tính tiền) / Viettel S-Invoice / VNPT / EasyInvoice / BKAV | ★ MISA meInvoice — cần kiểm sandbox + điều kiện tài khoản thử trước khi code; user (hoặc kế toán) đăng ký tài khoản |
| E2 | Đơn tại quầy | (a) hóa đơn khởi tạo từ máy tính tiền ngay khi bán; (b) chỉ khi khách yêu cầu; (c) gom cuối ngày | ★ theo hồ sơ cửa hàng, mặc định (a) — **cần kế toán xác nhận** loại hình được phép |
| E3 | Hồ sơ phát hành | một cho cả shop / theo từng cửa hàng | ★ một mặc định + cửa hàng ghi đè ký hiệu / loại |
| E4 | Thuế suất | một mức cho mọi hàng (hiện nay) / theo nhóm hàng | ★ theo nhóm hàng (`TaxCategory`), mặc định = `Invoices.VatRatePercent` |
| E5 | Hóa đơn điều chỉnh / thay thế | tự động qua API nhà cung cấp / kế toán làm trên cổng nhà cung cấp | ★ giai đoạn 1: kế toán làm trên cổng (như hiện nay), hệ thống đánh dấu cần điều chỉnh |

## 4. Thứ tự làm (sau khi duyệt)
1. Sửa lỗi đơn POS không tạo hóa đơn (handler cũng nghe đơn tạo thẳng ở Delivered / gọi qua `InvoiceIssuePolicy`).
2. `InvoiceIssuerProfile` + `InvoiceIssuePolicy` + registry adapter; chuyển `EInvoice:Provider` thành hồ sơ mặc định.
3. `TaxCategory` + bộ dựng dòng hóa đơn theo thuế suất.
4. Adapter nhà cung cấp đầu tiên (E1) trên sandbox của họ (cần tài khoản thử), test adapter bằng HTTP giả + probe sandbox opt-in.
5. Module tùy chọn `AddInvoicesModule()` cho gói.

## 5. Quyết định của user (2026-10-27)
- **E1 ★** MISA meInvoice là nhà cung cấp đầu tiên (adapter đầu tiên; thêm nhà cung cấp khác = thêm adapter). Trước khi
  code adapter: kiểm môi trường thử / tài khoản thử của MISA (chưa xác minh được qua tài liệu công khai).
- **E2 = generic, cấu hình theo shop** (user: "thiết kế generic, tới từng shop thì thêm cấu hình lập lúc nào"): thời điểm
  lập là một lựa chọn trong hồ sơ phát hành (`IssueTiming`: `OnDelivery` / `AtSale` / `OnCustomerRequest` /
  `EndOfDayBatch`), có giá trị mặc định theo kênh (online = khi giao như hiện nay; tại quầy = ngay khi bán). Khi nhận một
  shop thật, chỉ cần chọn giá trị trong hồ sơ của shop / cửa hàng (và kế toán của shop xác nhận loại hình) — không sửa code.
  Thêm cách lập mới = thêm một giá trị + nhánh trong `InvoiceIssuePolicy` (một chỗ).
- **E3 ★** một hồ sơ mặc định cho shop + cửa hàng ghi đè (ký hiệu, loại máy tính tiền, thời điểm).
- **E4 ★** thuế suất theo nhóm hàng (`TaxCategory`), mặc định = `Invoices.VatRatePercent`, snapshot lên dòng hóa đơn.
- **E5 = tự động qua API nhà cung cấp**: hoàn tiền / trả hàng / đổi giá sau khi đã phát hành → hệ thống tự lập hóa đơn
  điều chỉnh (hoặc thay thế khi hủy) qua adapter (`IEInvoiceProvider` thêm `AdjustAsync` / `ReplaceAsync`, idempotent
  theo mã tham chiếu như phát hành). Nhà cung cấp từ chối / không hỗ trợ → đánh dấu cần kế toán (như hiện nay) + thông báo.

## 6. Bổ sung (user 2026-10-27, lượt 2)
- **E5**: API nhà cung cấp lỗi / từ chối khi điều chỉnh / thay thế → chuyển sang xử lý thủ công **có theo dõi và cảnh báo**:
  hóa đơn mang trạng thái "cần xử lý tay" + lý do, vào danh sách việc của kế toán (`needsAttention`), thông báo Admin /
  kế toán, nhắc lại nếu quá hạn (setting số giờ), kế toán ghi số hóa đơn điều chỉnh đã làm trên cổng nhà cung cấp để đóng việc.
- **E2 — không phải shop nào cũng được chọn mọi cách lập** (user đúng): pháp luật áp theo diện của shop. Ví dụ (nguồn
  tổng hợp, **chưa đối chiếu văn bản gốc** — kế toán / luật sư xác nhận): từ 2025 (NĐ 70/2025 sửa NĐ 123/2020, TT 32/2025),
  hộ / cá nhân kinh doanh doanh thu từ 1 tỷ / năm và doanh nghiệp bán trực tiếp cho người tiêu dùng (siêu thị, bán lẻ, ăn
  uống, nhà hàng, khách sạn, vận tải hành khách, dịch vụ cá nhân…) thuộc diện **bắt buộc hóa đơn khởi tạo từ máy tính tiền**;
  thời điểm lập với hàng hóa là lúc chuyển quyền sở hữu; lập gộp cuối ngày chỉ trong trường hợp luật cho phép.
- **Thiết kế**: hồ sơ phát hành có **diện pháp lý** của shop (`InvoiceRegimeProfile`: loại chủ thể doanh nghiệp / hộ kinh
  doanh, ngành / bán trực tiếp người tiêu dùng, mức doanh thu, phương pháp tính thuế). Một bảng luật `InvoiceRegimeRules`
  (thuần, có **ngày hiệu lực** từng phiên bản luật) suy ra: loại hóa đơn bắt buộc (thường / máy tính tiền) và các
  `IssueTiming` được phép. Lưu hồ sơ với lựa chọn không được phép → 400 kèm lý do; mặc định chọn cách chặt nhất (lập khi
  chuyển quyền sở hữu). Luật đổi = thêm phiên bản bảng luật có ngày hiệu lực (không sửa service); mỗi hóa đơn snapshot
  phiên bản luật đã áp. Kế toán của shop xác nhận diện pháp lý khi nhận shop (cờ đã xác nhận + người / ngày).
- Lưu ý: hệ thống chỉ chặn các cấu hình rõ ràng trái luật theo bảng luật; nội dung bảng luật cần chuyên gia kế toán / pháp
  lý duyệt trước khi dùng thật.


## 7. Kiểm tra E1 — MISA meInvoice cho nhà phát triển (2026-10-27)
- Có môi trường test: `testapp.meinvoice.vn` (production `app.meinvoice.vn`) — theo doc.meinvoice.vn/about.
- **Không có** đăng ký sandbox tự phục vụ / tài liệu API công khai đầy đủ: trang API chỉ mô tả REST + JSON, nút "Đăng ký
  kết nối" → MISA liên hệ lại để làm thủ tục; không nêu miễn phí, không nêu cá nhân chưa có MST có được cấp tài khoản thử.
- Viettel S-Invoice: chỉ thấy địa chỉ demo / thư viện **không chính thức** của bên thứ ba; cũng cần tài khoản do Viettel cấp.
- Kết luận: adapter thật cần (a) MISA cấp tài khoản test theo diện đối tác phần mềm (gửi form kết nối, nói rõ là ISV tích
  hợp cho nhiều shop), hoặc (b) tài khoản của shop khách hàng đầu tiên. Tới lúc đó giữ `FakeEInvoiceProvider` + kiểm thử hợp
  đồng adapter; không viết adapter theo tài liệu suy đoán.

## 8. E6 — hồ sơ pháp lý phải được kiểm chứng, shop không tự nới (E6a–E6e ★ DUYỆT 2026-10-29) — ✅ ĐÃ LÀM 2026-10-29 (tests 15, live 21/21; còn: đối chiếu qua API nhà cung cấp thật — E6c c)
- **Có dính pháp lý**: loại hóa đơn và thời điểm lập do luật quy định theo diện người bán (NĐ 123/2020 sửa bởi NĐ 70/2025, TT 32/2025 —
  ⚠️ nguồn tổng hợp, kế toán / luật sư đối chiếu văn bản gốc). Hàng hóa: lập lúc chuyển quyền sở hữu / sử dụng; diện máy tính tiền
  (hộ kinh doanh ≥ 1 tỷ / năm, doanh nghiệp bán trực tiếp người tiêu dùng — gồm **ăn uống, nhà hàng**) lập theo từng lần bán.
- **Đã có**: bảng luật `InvoiceRegimeRules` chặn loại / thời điểm trái diện (400); phiên bản luật hiện tại không cho "gộp cuối ngày" /
  "khi khách yêu cầu". **Lỗ hổng**: dữ kiện diện (loại chủ thể, doanh thu ≥ 1 tỷ, bán trực tiếp) do Admin **tự khai** và
  `confirm-regime` cũng do Admin bấm → khai sai là né được hóa đơn máy tính tiền.

| Mã | Câu hỏi | Phương án | Khuyến nghị |
|---|---|---|---|
| E6a | Bằng chứng | hồ sơ kèm **thông báo chấp nhận đăng ký sử dụng hóa đơn điện tử của cơ quan thuế** (mẫu 01/TB-ĐKĐT) + giấy ĐKKD / hộ KD, lưu kho tài liệu riêng tư (có sẵn) | ★ |
| E6b | Kiểm tự động | luật thuần đối chiếu chéo: MST đúng định dạng; **ký hiệu hóa đơn** ký tự thứ 4 = `M` ⇔ hóa đơn máy tính tiền (vd. `C25MAA`); mẫu số `1` (GTGT) ⇔ khấu trừ, `2` (bán hàng) ⇔ trực tiếp; diện bắt buộc máy tính tiền mà ký hiệu không phải `M` → không cho phát hành | ★ (quy ước theo TT 78/2021, kế toán xác nhận) |
| E6c | Ai duyệt | (a) kế toán của shop (role riêng `Accountant`, khác người khai); (b) bên cung cấp phần mềm duyệt giấy tờ (khi bán thuê bao nhiều shop); (c) đối chiếu qua API nhà cung cấp hóa đơn (biết mẫu / ký hiệu đã đăng ký với thuế) | ★ (a) ngay + (c) khi có adapter thật + (b) khi làm thuê bao — (a) không chống được chủ + kế toán thông đồng; lớp ngoài (b)(c) + xác minh theo bậc: `design/seller-verification.md` |
| E6d | Sau khi duyệt | diện, loại, thời điểm, ký hiệu **khóa**; đổi → bản sửa chờ duyệt, bản cũ vẫn dùng tới khi bản mới duyệt; ghi nhật ký; chưa duyệt → **không phát hành qua nhà cung cấp thật** (fail closed) | ★ |
| E6e | Hộ KD vượt 1 tỷ trong năm | hệ thống cộng doanh thu năm, gần / vượt ngưỡng → cảnh báo Admin + kế toán cập nhật diện | ★ |

- Shop **không** tự chọn thời điểm lập ngoài những gì bảng luật cho phép theo diện đã duyệt; trong phạm vi được phép (vd. cửa hàng "ngay khi
  bán" hay "khi giao") mới là cấu hình của shop.

### 8.1 E6 — kế hoạch kỹ thuật (khảo sát source 2026-10-29)
Hiện có: `InvoiceIssuerProfile` (diện tự khai), `UpsertAsync` (Admin; đổi diện → xóa xác nhận), `ConfirmRegimeAsync` (Admin tự xác nhận), fail closed ở
`SalesInvoiceService.TryIssueAsync` (chưa xác nhận → không phát hành qua nhà cung cấp thật), kho tài liệu riêng tư `IPrivateDocumentStorage` (PO đang dùng).
| Bước | Nội dung |
|---|---|
| E6-1 role + duyệt + khóa | 🆕 role **Accountant** (seed id 7, cần email đã xác thực như role giữ tiền); màn hóa đơn mở cho `Admin,Accountant`. Hồ sơ chưa duyệt lần nào: Admin sửa trực tiếp. **Duyệt** (`POST …/{id}/approve`): chỉ Accountant, **khác người sửa gần nhất** (`UpdatedByUserId`), kiểm tự động E6b không còn lỗi chặn, có ít nhất 1 chứng từ thông báo chấp nhận (E6a) → khóa. Hồ sơ đã duyệt: sửa = 🆕 **bản đề xuất** (`InvoiceIssuerProfileRevisions`: giá trị đề xuất + lỗi kiểm + người đề xuất), bản đang dùng giữ nguyên tới khi Accountant duyệt bản đề xuất (khác người đề xuất) hoặc từ chối (lý do). Nhật ký = các bản đề xuất + lần duyệt. |
| E6-2 kiểm tự động (E6b) | 🆕 `InvoiceSeriesRules` (thuần, quy ước TT 78/2021 — kế toán xác nhận): ký hiệu 6 ký tự `[C|K][YY][T/D/L/M/N/B/G/H][2 chữ in hoa]`; loại máy tính tiền ⇔ ký tự thứ 4 = `M`; `YY` = năm phát hành (khác năm hiện tại → chặn phát hành, nhắc đăng ký ký hiệu năm mới); mẫu số `1` ⇔ khấu trừ, `2` ⇔ trực tiếp; MST đúng định dạng. Fail closed ở `TryIssueAsync`: chưa duyệt **hoặc** còn lỗi chặn → cần kế toán xem. |
| E6-3 chứng từ (E6a) | 🆕 `InvoiceIssuerDocuments` (hồ sơ, loại: thông báo chấp nhận 01/TB-ĐKĐT / giấy ĐKKD / khác, file trên kho riêng tư, người tải, lúc tải); tải lên / xem (link ký hạn ngắn) / xóa khi hồ sơ chưa duyệt — như chứng từ PO. |
| E6-4 ngưỡng doanh thu (E6e) | Worker hằng ngày: hồ sơ hộ kinh doanh chưa khai ≥ 1 tỷ → cộng doanh thu năm (đơn đã giao / hoàn tất thuộc phạm vi hồ sơ: mặc định = mọi đơn trừ cửa hàng có hồ sơ riêng; hồ sơ cửa hàng = đơn của cửa hàng) → đạt `Invoice.RevenueAlertPercent` (90 %) / 100 % của 1 tỷ → báo Admin + Accountant một lần / mức / năm. |
Không đổi: bảng luật `InvoiceRegimeRules` (shop chỉ chọn trong phạm vi luật cho phép theo diện đã duyệt).
