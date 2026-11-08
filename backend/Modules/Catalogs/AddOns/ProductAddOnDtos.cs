// DTO của add-on (s15r phase 1, design/product-addons.md)

// POST/PUT api/admin/addons. Đúng một trong ProductId / CategoryId.
public class ProductAddOnUpsertDto
{
    public int? ProductId { get; set; }
    public int? CategoryId { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    // Giá của loại None / Text (≥ 0); loại Choice lấy giá từng lựa chọn
    public decimal Price { get; set; }
    public AddOnInputType InputType { get; set; }
    public int? MaxTextLength { get; set; }
    public AddOnPricingBasis PricingBasis { get; set; }
    public bool IsRefundable { get; set; } = true;
    public bool IsPersonalised { get; set; }
    public int? MaterialVariantId { get; set; }
    public int MaterialQuantity { get; set; } = 1;
    // s15r: đóng gói (0 không ảnh hưởng, 1 cộng thêm, 2 thay thế); gram / cm
    public AddOnPackagingEffect PackagingEffect { get; set; }
    public decimal PackagingWeight { get; set; }
    public decimal PackagingLength { get; set; }
    public decimal PackagingWidth { get; set; }
    public decimal PackagingHeight { get; set; }
    // Chỉ add-on Thay thế: tối đa N cái mỗi kiện (null = không giới hạn riêng)
    public int? MaxUnitsPerParcel { get; set; }
    public bool IsActive { get; set; } = true;
    public int? SortOrder { get; set; }
    // Sửa: lựa chọn có ChoiceId được cập nhật, không có ChoiceId được thêm; lựa chọn cũ không gửi lên bị tắt (không xóa)
    public List<ProductAddOnChoiceUpsertDto> Choices { get; set; } = [];
}

public class ProductAddOnChoiceUpsertDto
{
    public int? ChoiceId { get; set; }
    public string? Label { get; set; }
    public decimal Price { get; set; }
    public bool IsActive { get; set; } = true;
    public int? SortOrder { get; set; }
}

// Admin xem đầy đủ (kể cả lựa chọn đã tắt)
public class ProductAddOnDto
{
    public int AddOnId { get; set; }
    public int? ProductId { get; set; }
    // Tên sản phẩm gắn dịch vụ (màn quản trị hiện tên thay "#id"); null khi dùng chung cho danh mục
    public string? ProductName { get; set; }
    public int? CategoryId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public AddOnInputType InputType { get; set; }
    public int? MaxTextLength { get; set; }
    public AddOnPricingBasis PricingBasis { get; set; }
    public bool IsRefundable { get; set; }
    public bool IsPersonalised { get; set; }
    public int? MaterialVariantId { get; set; }
    public string? MaterialSku { get; set; }
    public int MaterialQuantity { get; set; }
    public AddOnPackagingEffect PackagingEffect { get; set; }
    public decimal PackagingWeight { get; set; }
    public decimal PackagingLength { get; set; }
    public decimal PackagingWidth { get; set; }
    public decimal PackagingHeight { get; set; }
    // Chỉ add-on Thay thế: tối đa N cái mỗi kiện (null = không giới hạn riêng)
    public int? MaxUnitsPerParcel { get; set; }
    public bool IsActive { get; set; }
    public int SortOrder { get; set; }
    public List<ProductAddOnChoiceDto> Choices { get; set; } = [];
}

public class ProductAddOnChoiceDto
{
    public int ChoiceId { get; set; }
    public string Label { get; set; } = "";
    public decimal Price { get; set; }
    public bool IsActive { get; set; }
    public int SortOrder { get; set; }
}

// GET api/products/{productId}/addons: add-on khách chọn được cho sản phẩm (đang bật, trừ add-on danh mục bị loại)
public class ProductAddOnOptionDto
{
    public int AddOnId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public AddOnInputType InputType { get; set; }
    public int? MaxTextLength { get; set; }
    public AddOnPricingBasis PricingBasis { get; set; }
    public bool IsRefundable { get; set; }
    public bool IsPersonalised { get; set; }
    // s15r: khách biết add-on đổi quy cách đóng gói (phí ship có thể đổi)
    public AddOnPackagingEffect PackagingEffect { get; set; }
    // false = vật tư (giấy gói, ruy băng…) không đủ tồn cho số lượng hỏi → không chọn được
    public bool Available { get; set; }
    public List<ProductAddOnChoiceOptionDto> Choices { get; set; } = [];
}

public class ProductAddOnChoiceOptionDto
{
    public int ChoiceId { get; set; }
    public string Label { get; set; } = "";
    public decimal Price { get; set; }
}

// Add-on danh mục đang tắt cho một sản phẩm
public class ProductAddOnExclusionDto
{
    public int AddOnId { get; set; }
    public string Name { get; set; } = "";
}

// PUT api/admin/addons/{id}/packaging-overrides/products/{productId} | variants/{variantId}: quy cách 1 đơn vị ĐẦY ĐỦ khi có add-on
public class AddOnPackagingOverrideDto
{
    public int OverrideId { get; set; }
    public int AddOnId { get; set; }
    public int? ProductId { get; set; }
    public int? ProductVariantId { get; set; }
    public decimal Weight { get; set; }
    public decimal Length { get; set; }
    public decimal Width { get; set; }
    public decimal Height { get; set; }
}

public class AddOnPackagingOverrideInput
{
    public decimal Weight { get; set; }
    public decimal Length { get; set; }
    public decimal Width { get; set; }
    public decimal Height { get; set; }
}
