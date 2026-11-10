using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// P4: mã quét → variant. Một nơi duy nhất (màn tra mã, đóng gói, nhận hàng PO đều gọi ResolveAsync):
// mã chính → mã phụ (P4b) → SKU.
public interface IVariantLookupService
{
    Task<VariantLookupDto> LookupAsync(string? code, CancellationToken cancellationToken = default);
    // null = không có hàng nào mang mã này
    Task<ResolvedCode?> ResolveAsync(string? code, CancellationToken cancellationToken = default);
}

public sealed record ResolvedCode(int VariantId, string MatchedBy);

public class VariantLookupDto
{
    public int ProductVariantId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string Sku { get; set; } = "";
    public string? Barcode { get; set; }
    // "Barcode" | "ExtraBarcode" | "Sku": mã quét khớp theo cột nào
    public string MatchedBy { get; set; } = "";
    // Variant hoặc sản phẩm đang ngừng bán (kho vẫn cần nhận diện hàng)
    public bool IsActive { get; set; }
    public List<OptionValueDto> OptionValues { get; set; } = [];
}

public class VariantLookupService(IProductVariantRepository variants) : IVariantLookupService
{
    public async Task<ResolvedCode?> ResolveAsync(string? code, CancellationToken cancellationToken = default)
    {
        var normalized = BarcodeRules.Normalize(code) ?? throw new BadRequestException("Cần nhập mã quét.");
        if (normalized.Length > BarcodeRules.MaxLength * 2)
            throw new BadRequestException("Mã quét quá dài.");

        // SKU cũ có thể chứa chữ thường: thử mã nguyên văn khi bản chữ hoa không khớp (DB phân biệt hoa thường)
        var found = await variants.FindIdByCodeAsync(normalized, cancellationToken)
            ?? (code!.Trim() != normalized ? await variants.FindIdByCodeAsync(code.Trim(), cancellationToken) : null);
        return found is { } f ? new ResolvedCode(f.VariantId, f.MatchedBy) : null;
    }

    public async Task<VariantLookupDto> LookupAsync(string? code, CancellationToken cancellationToken = default)
    {
        var resolved = await ResolveAsync(code, cancellationToken)
            ?? throw new NotFoundException($"Không tìm thấy hàng có mã {BarcodeRules.Normalize(code)}.");
        var variant = await variants.GetForLookupAsync(resolved.VariantId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy ProductVariant.");

        return new VariantLookupDto
        {
            ProductVariantId = variant.Id,
            ProductId = variant.ProductID,
            ProductName = variant.Product?.ProductName ?? "",
            Sku = variant.SKU,
            Barcode = variant.Barcode,
            MatchedBy = resolved.MatchedBy,
            IsActive = variant.IsActive && (variant.Product?.IsActive ?? false),
            OptionValues = variant.ProductVariantValues
                .OrderBy(x => x.OptionValue.ProductOptions.SortOrder).ThenBy(x => x.OptionValue.SortOrder)
                .Select(x => new OptionValueDto
                {
                    OptionId = x.OptionValue.ProductOptionID,
                    OptionValueID = x.OptionValueID,
                    OptionName = x.OptionValue.ProductOptions.OptionName,
                    OptionValueName = x.OptionValue.Value
                }).ToList()
        };
    }
}

// Màn hình quét: Admin + Warehouse (không có giá / giá vốn)
[ApiController]
[Route("api/warehouse/variants")]
[Authorize(Roles = "Admin,Warehouse")]
public class VariantLookupController(IVariantLookupService lookup) : ControllerBase
{
    [HttpGet("lookup")]
    [ProducesResponseType<VariantLookupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lookup([FromQuery] string? code, CancellationToken ct) => Ok(await lookup.LookupAsync(code, ct));
}
