# Đề xuất: mẫu option + thông số theo danh mục (category templates)

Trạng thái: **user duyệt 2026-10-21 (5.1 B, 5.2 A, 5.3, 5.4 C, lộ trình O1–O3)**. O1, O2, O3 xong (s15e 2026-10-21, guide §7); add-on (§6b) còn trong backlog.

## 1. Hiện trạng (đã kiểm trong code)
- **Option** (biến thể): `ProductOptions` (thuộc 1 product) → `OptionValue` (thuộc 1 option) → `ProductVariantValue` (variant chọn value). Mỗi sản phẩm mới phải tạo tay: 1 option = 1 request, mỗi value = 1 request, mỗi variant = 1 request. Ví dụ áo 2 option (Màu 4 giá trị, Size 5 giá trị) = 2 + 9 request, rồi 20 request tạo variant.
- **Đã làm s15d (trước đề xuất này)**: sản phẩm không tùy chọn tự có variant mặc định (`hasOptions = false` + `price`), variant nhận tồn ban đầu theo kho, `VariantOptionRules` (đủ option, tổ hợp duy nhất). Bộ sinh variant bên dưới sẽ dùng lại rule này.
- **Attribute** (thông số kỹ thuật, không tạo biến thể): `Attribute` dùng chung toàn shop (Name, Unit, DataType String/Decimal/Integer/Boolean) → giá trị ở `ProductAttribute` (cấp sản phẩm, vd "Màn hình 6.1 inch") hoặc `ProductVariantSpecification` (cấp variant, vd "Khối lượng 171 g" của bản Pro). Chỉ có create/get/delete (không có sửa giá trị), API riêng (`api/products/{id}/attributes`, `api/product-variants/{id}/specifications`), chi tiết sản phẩm không trả kèm, chưa dùng để lọc/tìm. Không liên quan tới đóng gói/ship (đã có `PackagingSpec` riêng).

## 2. Phân vai đề xuất
| | Option | Attribute |
|---|---|---|
| Ý nghĩa | Khách **chọn** khi mua, mỗi tổ hợp = 1 variant (giá, SKU, tồn riêng) | Thông tin **mô tả**, khách đọc / lọc, không tạo variant |
| Ví dụ | Màu, Size, Dung lượng | Chất liệu, Màn hình, Pin, Xuất xứ, Bảo hành |
| Giá trị | Chữ, danh sách tùy sản phẩm | Có kiểu (số + đơn vị, đúng/sai, chữ) → lọc theo khoảng được |
| Cấp | Product (danh sách) → Variant (chọn 1 giá trị mỗi option) | Product, hoặc Variant nếu khác theo bản |

Quy tắc: thứ gì khách chọn và làm đổi giá/tồn → option; còn lại → attribute.

## 3. Thiết kế: mẫu theo danh mục, sản phẩm giữ bản sao
### Bảng mới (migration cộng thêm, không sửa dữ liệu cũ)
- `OptionTemplates` (Id, Name unique, SortOrder) — tên option dùng chung: "Màu", "Size".
- `OptionTemplateValues` (Id, OptionTemplateId, Value, SortOrder; unique (template, value)) — giá trị gợi ý: Đen, Trắng…
- `CategoryOptionTemplates` (CategoryId, OptionTemplateId, SortOrder) — danh mục "Áo" gợi ý Màu + Size.
- `CategoryAttributes` (CategoryId, AttributeId, Level = Product|Variant, IsRequired, SortOrder) — danh mục "Điện thoại" gợi ý Màn hình, Pin…
- Cột mới nullable: `ProductOptions.OptionTemplateId`, `OptionValue.OptionTemplateValueId` (chỉ để truy vết / lọc chung; null = option tự thêm).

### Vì sao sản phẩm **sao chép** chứ không trỏ thẳng vào mẫu
- Sửa mẫu (đổi "Đỏ" → "Đỏ đô", xóa "Xám") không làm đổi sản phẩm / variant / đơn đã bán.
- Mỗi sản phẩm tùy biến tự do (iPhone có "Titan tự nhiên", áo này không có size XXL) mà không làm bẩn danh sách chung.
- Giữ nguyên toàn bộ luồng hiện có (giỏ, checkout, khuyến mãi theo variant, đơn) vì vẫn dùng `ProductOptions` / `OptionValue` như cũ.
- Cột liên kết vẫn cho phép sau này lọc storefront "Màu = Đen" trên nhiều sản phẩm.

### Luồng admin tạo sản phẩm (từ ~31 request còn 2–3)
1. `GET api/categories/{id}/templates` → option gợi ý (kèm giá trị) + attribute gợi ý (kèm kiểu, đơn vị, bắt buộc).
2. `POST api/Product` (hoặc `PUT api/Product/{id}/options`) nhận thêm:
   `options: [{ templateId?, name?, values: [{ templateValueId?, value? }] }]` — chọn option có sẵn, bỏ/thêm giá trị theo sản phẩm, hoặc option tự gõ (không có templateId). Một transaction; trùng tên → 400 như hiện tại.
   `attributes: [{ attributeId, value… }]` — thiếu attribute bắt buộc của danh mục → 400.
3. `POST api/Product/{id}/variants/generate { valueIds theo từng option, skuPrefix, price }` → tạo mọi tổ hợp chưa có (SKU tự sinh duy nhất, giá mặc định); admin sửa giá/SKU từng dòng sau. Tổ hợp đã có thì bỏ qua (gọi lại an toàn).
- Tùy chọn: "lưu option tự thêm thành mẫu của danh mục" (1 nút) để lần sau có sẵn.
- Sau khi tạo, sửa/xóa/thêm value của riêng sản phẩm dùng API hiện có; value đang được variant dùng vẫn 409.

### Admin quản lý mẫu
- CRUD `api/admin/option-templates` (+ values), `PUT api/admin/categories/{id}/option-templates`, `PUT api/admin/categories/{id}/attributes`. Xóa mẫu không ảnh hưởng sản phẩm đã tạo (chỉ bỏ liên kết).

### Attribute đi kèm
- **Làm s15e (user yêu cầu "hoàn thiện attribute")**: sửa giá trị (`PUT`), một luật kiểm giá trị theo kiểu dùng chung, `displayValue`, trả thông số trong chi tiết sản phẩm/variant (guide §7). `CategoryAttributes` đi cùng mẫu option (chờ duyệt mục 6).
- Sau này: lọc danh sách sản phẩm theo attribute (`GET api/Product?attr[5]=4000-6000`).

## 4. Phạm vi / rủi ro
- Danh mục hiện là danh sách phẳng (không có cha/con); nếu thêm cây danh mục sau thì mẫu kế thừa từ danh mục cha.
- Không đổi hợp đồng API cũ (chỉ thêm trường/endpoint). Frontend cần màn hình chọn mẫu + bảng sinh variant.
- Ước lượng: 1 migration cộng thêm, ~6 endpoint, rule class cho sinh tổ hợp (`VariantCombinationRules`, thuần, test được), test harness cho luồng tạo sản phẩm 1 lần.

## 5. Phân tích 4 câu hỏi của user (s15e, 2026-10-21)

### 5.1 Option bắt buộc / không bắt buộc?
| Phương án | Ưu | Nhược |
|---|---|---|
| A. Thêm cờ Required/Optional cho option biến thể | Admin linh hoạt | Variant thành tổ hợp **thiếu**: "Đen" và "Đen/M" cùng tồn tại → khách không chọn Size thì nhận variant nào? tồn kho tách đôi, giá mơ hồ, khuyến mãi/đóng gói theo variant sai |
| B. Option biến thể luôn bắt buộc (hiện tại) + **ma trận thưa** | Mỗi lựa chọn đầy đủ = đúng 1 SKU, tồn/giá rõ | Cần UI ẩn tổ hợp không tồn tại |
| C. B + khái niệm riêng "tùy chọn thêm" (add-on) | Đúng thực tế: khắc tên, gói quà, bảo hành mở rộng là **dịch vụ/phụ phí kèm dòng hàng**, không phải SKU | Tính năng mới (giá cộng thêm, snapshot vào OrderItem) |

**Đề xuất: B ngay, C khi có nhu cầu.** Biến thể = tổ hợp đầy đủ, nhưng không bắt buộc tạo mọi tổ hợp (Áo Đỏ chỉ có M, L → chỉ tạo 2 variant; giao diện khách làm mờ tổ hợp không có). Thứ gì "có hoặc không cũng được" là add-on, không phải option. Shopify, Lazada, Shopee đều theo mô hình này.

### 5.2 Sản phẩm không có option: variant mặc định hay option `None`?
| Phương án | Ưu | Nhược |
|---|---|---|
| A. Variant mặc định, tập giá trị rỗng (hiện tại) | Dữ liệu thật, không có bản ghi giả; `options.length == 0` là đủ để UI hiểu; luật đã có + test | Truy vấn phải xử lý trường hợp tập rỗng (đã xử lý trong `VariantOptionRules`) |
| B. Option đặc biệt `None` / "Mặc định" với 1 value | Mọi variant đều ≥ 1 value, code đồng nhất | Bản ghi giả lọt ra khắp nơi: bộ lọc storefront, tên variant "Mặc định", báo cáo, mẫu theo danh mục; phải nhớ ẩn ở mọi màn hình; khi chuyển sang có option phải xóa/đổi tên option giả |

**Đề xuất: giữ A.** Trạng thái "không có option" là trạng thái thật của dữ liệu, không cần bản ghi giả. Không lưu thêm cờ `HasOptions` trong DB (suy ra từ số option, một nguồn sự thật); `hasOptions` chỉ là tham số lúc tạo.

### 5.3 Chuyển sản phẩm đơn → có tùy chọn
Hiện tại: thêm option + value → ngừng bán/xóa variant mặc định → tạo variant mới. Nhược: variant cũ (SKU, tồn, số đã bán, đơn cũ, ảnh, quy cách đóng gói, thông số) bị bỏ, tồn kho phải chuyển tay.

**Đề xuất: "thêm option = gán giá trị cho mọi variant hiện có"** (cách Shopify làm), một thao tác nguyên tử:
`POST api/Product/{id}/options { name, values[], valueForExistingVariants }`
- Tạo option + các value, rồi gán `valueForExistingVariants` (vd "Đen") cho **tất cả** variant hiện có → variant mặc định trở thành "Đen", giữ nguyên Id/SKU/tồn/lịch sử/ảnh; các variant khác thêm sau (hoặc bằng bộ sinh tổ hợp).
- Thêm option thứ 2 cho sản phẩm đã có variant: cũng bắt buộc `valueForExistingVariants` (vd Size = "Free size") → **bất biến "mỗi variant có đủ mọi option" luôn đúng** (vá luôn lỗ hổng hiện tại: thêm option sau khi đã có variant làm variant cũ bị thiếu).
- Xóa option: chỉ khi sau khi bỏ option đó các tổ hợp còn lại vẫn khác nhau (không thì 409, admin gộp/ngừng bán variant trước); variant còn lại bỏ value của option đó. Xóa option cuối cùng → sản phẩm quay lại dạng đơn nếu còn đúng 1 variant.
- Bỏ luật "còn variant mặc định đang bán thì chặn": không cần nữa vì variant mặc định không còn tồn tại song song với variant có option.
- Kiểm bằng `VariantOptionRules` (thêm hàm thuần `CanRemoveOption`), test harness cho cả 3 luồng.

### 5.4 Option và Category hiện có quan hệ gì?
**Hiện tại không có quan hệ nào**: option gắn trực tiếp với **sản phẩm** (`ProductOptions.ProductID`), category không biết gì về option. Vì vậy mỗi sản phẩm tạo option lại từ đầu.

| Phương án | Ưu | Nhược |
|---|---|---|
| A. Option thuộc Category (sản phẩm dùng chung option của category) | Ít bản ghi | Sửa ở category làm đổi mọi sản phẩm/đơn cũ; sản phẩm không tùy biến được; sản phẩm đổi category thì gãy |
| B. Option chỉ theo sản phẩm (hiện tại) | Độc lập, an toàn | Nhập lặp lại, không lọc chung được |
| C. **Thư viện option độc lập + mẫu theo category + sản phẩm giữ bản sao** (mục 3) | Tái sử dụng, category chỉ "gợi ý" (nhiều-nhiều: "Màu" dùng cho Áo, Giày, Túi), sản phẩm vẫn tùy biến, sửa mẫu không ảnh hưởng dữ liệu cũ, lọc chung qua `OptionTemplateValueId` | Thêm 3 bảng + 2 cột nullable |

**Đề xuất: C** — đúng ý user: option quản lý độc lập với category, category chỉ giữ danh sách mẫu gợi ý. Thêm `SortOrder` cho option/value của sản phẩm (S, M, L hiển thị đúng thứ tự) và để mở rộng sau: kiểu hiển thị value (ô màu `#hex`, ảnh).

## 6. Lộ trình đề xuất (chờ duyệt)
1. **Đợt O1** (không cần migration ngoài `SortOrder`): luồng thêm option có `valueForExistingVariants` + xóa option an toàn (5.3), bỏ luật chặn variant mặc định, `SortOrder`.
2. **Đợt O2** (migration cộng thêm): thư viện option + mẫu theo category + `CategoryAttributes` (5.4, mục 3), tạo sản phẩm kèm option/attribute trong 1 request.
3. **Đợt O3**: bộ sinh variant theo tổ hợp.
4. Sau: add-on (5.1 C), lọc storefront theo option/attribute.

## 6b. Backlog: add-on (tùy chọn thêm) — user yêu cầu ghi lại để làm sau (2026-10-21)
- **Vấn đề**: thứ khách "có hoặc không cũng được" (khắc tên, gói quà, thiệp, bảo hành mở rộng, lắp đặt) không phải option biến thể (5.1) — không có SKU/tồn riêng, chỉ cộng phí/ghi chú vào dòng hàng.
- **Hành vi đề xuất**: `ProductAddOns` (ProductId hoặc CategoryId, Name, Price ≥ 0, InputType None | Text (vd nội dung khắc, MaxLength) | Choice, IsActive, SortOrder); khách chọn add-on khi thêm giỏ / mua ngay; checkout tính giá add-on vào tạm tính (một nơi: `CheckoutPricing`); `OrderItemAddOns` **snapshot** tên, giá, nội dung khách nhập; kho thấy add-on trong danh sách đóng gói; hoàn tiền tính cả phần add-on của dòng hàng (policy refund theo giá đã trả).
- **Module ảnh hưởng**: Catalog, Cart, Checkout (`CheckoutPricing`), Orders (snapshot), Packing (hiển thị), Payments/Refunds (giá đã trả), Promotions (có giảm trên add-on không — **quyết định user**).
- **Phương án khác**: add-on là sản phẩm Gift/Service riêng thêm vào giỏ (đơn giản hơn nhưng không gắn được với dòng hàng, không nhập nội dung khắc được).
- **Ước lượng**: 1 migration cộng thêm, ~5 endpoint, test harness cho giỏ → đơn → hoàn tiền. Ưu tiên: sau O1–O3 và procurement P1–P2.

## 7. Cần user quyết định
1. Duyệt 5.1 B (không có option "không bắt buộc"; add-on là tính năng riêng về sau).
2. Duyệt 5.2 A (giữ variant mặc định, không dùng option `None`).
3. Duyệt 5.3 (thêm option gán giá trị cho variant hiện có; bỏ luật chặn) — **đổi hành vi API đã có**.
4. Duyệt 5.4 C + lộ trình O1 → O3 (migration cộng thêm trên DB dev sau backup).
