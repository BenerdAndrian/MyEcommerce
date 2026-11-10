using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// O3 (user duyệt lộ trình O1–O3): sinh variant theo tổ hợp giá trị đã chọn của mọi option.
public class GenerateVariantsDto
{
    // Giá trị chọn cho từng option của sản phẩm (mỗi option ≥ 1 giá trị)
    public List<int> OptionValueIds { get; set; } = new();

    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Giá phải lớn hơn hoặc bằng 0.")]
    public decimal Price { get; set; }

    // Có → SKU = {SkuPrefix}-{giá trị không dấu}, vd AO-DEN-M; bỏ trống → SP{productId}-{n}
    [StringLength(60)]
    public string? SkuPrefix { get; set; }

    // Tồn ban đầu cho MỖI variant mới (tùy chọn)
    public List<InitialStockDto> InitialStocks { get; set; } = new();

    // Thông số cấp phiên bản cho MỖI variant mới (sửa riêng từng phiên bản sau); bắt buộc của danh mục phải có
    public List<CreateProductAttributeDto> Attributes { get; set; } = new();
}

public class GenerateVariantsResultDto
{
    public List<GetProductVariantResponseDto> Created { get; set; } = [];
    // Số tổ hợp đã có variant (bỏ qua)
    public int SkippedExisting { get; set; }
}

public static class VariantCombinationRules
{
    public const int MaxCombinations = 200;

    // Tích Descartes theo thứ tự option rồi thứ tự value: [[Đen,M],[Đen,L],[Trắng,M]…]
    public static List<List<int>> Combinations(IReadOnlyList<IReadOnlyList<int>> valuesPerOption)
    {
        var result = new List<List<int>> { new() };
        foreach (var values in valuesPerOption)
            result = result.SelectMany(prefix => values.Select(v => prefix.Append(v).ToList())).ToList();
        return result;
    }

    // "Đen", "Size M" → "DEN-SIZEM" (không dấu, chữ hoa, chỉ chữ/số)
    public static string SkuPart(IEnumerable<string> values) =>
        string.Join("-", values.Select(Slug).Where(x => x.Length > 0));

    private static string Slug(string value)
    {
        var normalized = value.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in normalized)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c))
                sb.Append(char.ToUpperInvariant(c));
        return sb.ToString();
    }
}

public interface IVariantGeneratorService
{
    Task<GenerateVariantsResultDto> GenerateAsync(int productId, GenerateVariantsDto dto, CancellationToken ct = default);
}

public class VariantGeneratorService(
    IProductRepository products,
    IProductOptionRepository options,
    IOptionValueRepository optionValues,
    IProductVariantRepository variants,
    IProductVariantService variantService,
    IUnitOfWork unitOfWork) : IVariantGeneratorService
{
    public async Task<GenerateVariantsResultDto> GenerateAsync(int productId, GenerateVariantsDto dto, CancellationToken ct = default)
    {
        if (await products.GetByIdAsync(productId) == null)
            throw new NotFoundException("Không tìm thấy sản phẩm.");

        var productOptions = await options.GetByProductIdAsync(productId);
        if (productOptions.Count == 0)
            throw new BadRequestException("Sản phẩm chưa có tùy chọn; thêm tùy chọn trước khi sinh biến thể.");

        var ids = (dto.OptionValueIds ?? []).Distinct().ToList();
        var chosen = await optionValues.GetByIdWithProductOptionsAsync(ids);
        if (chosen.Count != ids.Count || chosen.Any(x => x.ProductOptions.ProductID != productId))
            throw new BadRequestException("Có giá trị không tồn tại hoặc không thuộc sản phẩm này.");

        var perOption = productOptions
            .Select(o => (Option: o, Values: chosen.Where(v => v.ProductOptionID == o.Id).OrderBy(v => v.SortOrder).ThenBy(v => v.Id).ToList()))
            .ToList();
        var missing = perOption.Where(x => x.Values.Count == 0).Select(x => x.Option.OptionName).ToList();
        if (missing.Count > 0)
            throw new BadRequestException($"Chọn ít nhất một giá trị cho mỗi tùy chọn, còn thiếu: {string.Join(", ", missing)}.");

        var combinations = VariantCombinationRules.Combinations(perOption.Select(x => (IReadOnlyList<int>)x.Values.Select(v => v.Id).ToList()).ToList());
        if (combinations.Count > VariantCombinationRules.MaxCombinations)
            throw new BadRequestException($"Tối đa {VariantCombinationRules.MaxCombinations} tổ hợp mỗi lần (đang chọn {combinations.Count}).");

        var existing = (await variants.GetByProductIdWithValuesAsync(productId))
            .Select(v => v.ProductVariantValues.Select(x => x.OptionValueID).OrderBy(x => x).ToList())
            .Select(x => string.Join(",", x))
            .ToHashSet();
        var valueText = chosen.ToDictionary(x => x.Id, x => x.Value);
        var prefix = string.IsNullOrWhiteSpace(dto.SkuPrefix) ? null : dto.SkuPrefix.Trim().ToUpperInvariant();

        var result = new GenerateVariantsResultDto();
        var ownsTransaction = !unitOfWork.HasActiveTransaction;
        if (ownsTransaction)
            await unitOfWork.BeginTransactionAsync();
        try
        {
            foreach (var combination in combinations)
            {
                if (existing.Contains(string.Join(",", combination.OrderBy(x => x))))
                {
                    result.SkippedExisting++;
                    continue;
                }

                // Một nơi kiểm + tạo variant (VariantOptionRules, SKU duy nhất, tồn ban đầu)
                result.Created.Add(await variantService.CreateAsync(productId, new CreateProductVariantDto
                {
                    SKU = prefix == null ? null : $"{prefix}-{VariantCombinationRules.SkuPart(combination.Select(id => valueText[id]))}",
                    Price = dto.Price,
                    OptionValueIDs = combination,
                    InitialStocks = dto.InitialStocks ?? [],
                    Attributes = dto.Attributes ?? []
                }));
            }

            if (ownsTransaction)
                await unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            if (ownsTransaction)
                await unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return result;
    }
}

[ApiController]
[Authorize(Roles = "Admin")]
public class VariantGeneratorController(IVariantGeneratorService generator) : ControllerBase
{
    // POST api/products/{productId}/variants/generate — tổ hợp đã có được bỏ qua (gọi lại an toàn)
    [HttpPost("api/products/{productId:int}/variants/generate")]
    [ProducesResponseType<GenerateVariantsResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Generate(int productId, GenerateVariantsDto dto, CancellationToken ct) =>
        Ok(await generator.GenerateAsync(productId, dto, ct));
}
