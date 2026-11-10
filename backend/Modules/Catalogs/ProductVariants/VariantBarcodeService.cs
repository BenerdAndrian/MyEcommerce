using System.ComponentModel.DataAnnotations;
using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

// P4b: một nơi cho mọi việc về mã của variant — kiểm mã không mơ hồ, sinh EAN-13 nội bộ, bổ sung mã cho variant cũ,
// mã phụ (nhiều mã cho cùng 1 hàng). Mã quét → variant: VariantLookupService.
public interface IVariantBarcodeService
{
    // Mã quét phải chỉ về đúng 1 variant: mã chính không trùng mã chính / SKU / mã phụ khác; SKU không trùng mã của variant khác
    Task EnsureCodesFreeAsync(int variantId, string sku, string? barcode);
    // Gán EAN-13 nội bộ cho variant đã có Id (không SaveChanges); tắt bằng Barcodes:AutoGenerateInternal = false
    Task AssignInternalIfMissingAsync(ProductVariants variant);
    Task<int> GenerateMissingAsync(CancellationToken cancellationToken = default);
    Task<List<VariantBarcodeDto>> ListExtraAsync(int variantId, CancellationToken cancellationToken = default);
    Task<VariantBarcodeDto> AddExtraAsync(int variantId, AddVariantBarcodeDto dto, CancellationToken cancellationToken = default);
    Task RemoveExtraAsync(int variantId, int barcodeId, CancellationToken cancellationToken = default);
}

public class AddVariantBarcodeDto
{
    [Required, StringLength(BarcodeRules.MaxLength)] public string Code { get; set; } = "";
    public VariantBarcodeSource Source { get; set; }
    public int? PartnerId { get; set; }
    [StringLength(300)] public string? Note { get; set; }
}

public class VariantBarcodeDto
{
    public int BarcodeId { get; set; }
    public int ProductVariantId { get; set; }
    public string Code { get; set; } = "";
    public VariantBarcodeSource Source { get; set; }
    public int? PartnerId { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class VariantBarcodeService(
    StoreDbContext db,
    IProductVariantRepository variants,
    IOptions<BarcodeOptions> options,
    TimeProvider timeProvider) : IVariantBarcodeService
{
    private const int MaxAttempts = 10;

    public async Task EnsureCodesFreeAsync(int variantId, string sku, string? barcode)
    {
        // (SKU trùng SKU đã bị ProductVariantService chặn trước → ở đây chỉ còn trùng mã vạch / mã phụ)
        var normalizedSku = BarcodeRules.Normalize(sku);
        if (normalizedSku != null && await CodeTakenAsync(variantId, normalizedSku, ignoreOwnAliases: true))
            throw new ConflictException("SKU trùng mã vạch của một biến thể khác.");

        if (barcode != null && await CodeTakenAsync(variantId, barcode, ignoreOwnAliases: false))
            throw new ConflictException("Mã vạch đã được dùng (mã vạch, mã phụ hoặc SKU của biến thể khác).");
    }

    public async Task AssignInternalIfMissingAsync(ProductVariants variant)
    {
        if (!options.Value.AutoGenerateInternal || variant.Barcode != null)
            return;
        variant.Barcode = await NextInternalAsync(variant.Id);
    }

    // Variant tạo trước P4b (hoặc khi tắt tự sinh): bổ sung mã nội bộ cho mọi variant chưa có mã. Gọi lại an toàn.
    public async Task<int> GenerateMissingAsync(CancellationToken cancellationToken = default)
    {
        var missing = await db.Set<ProductVariants>().Where(x => x.Barcode == null).OrderBy(x => x.Id).ToListAsync(cancellationToken);
        foreach (var variant in missing)
            variant.Barcode = await NextInternalAsync(variant.Id);
        await db.SaveChangesAsync(cancellationToken);
        return missing.Count;
    }

    public async Task<List<VariantBarcodeDto>> ListExtraAsync(int variantId, CancellationToken cancellationToken = default)
    {
        await EnsureVariantAsync(variantId, cancellationToken);
        return await db.Set<ProductVariantBarcode>().AsNoTracking().Where(x => x.ProductVariantId == variantId)
            .OrderBy(x => x.Id).Select(x => ToDto(x)).ToListAsync(cancellationToken);
    }

    public async Task<VariantBarcodeDto> AddExtraAsync(int variantId, AddVariantBarcodeDto dto, CancellationToken cancellationToken = default)
    {
        await EnsureVariantAsync(variantId, cancellationToken);
        if (!Enum.IsDefined(dto.Source))
            throw new BadRequestException("Nguồn mã không hợp lệ.");
        var code = BarcodeRules.NormalizeForStorage(dto.Code) ?? throw new BadRequestException("Cần nhập mã.");
        if (dto.PartnerId is { } partnerId && !await db.Set<Partner>().AnyAsync(x => x.Id == partnerId, cancellationToken))
            throw new NotFoundException("Không tìm thấy đối tác.");
        // Kể cả mã chính / SKU của chính variant này (thêm làm mã phụ là thừa)
        if (await CodeTakenAsync(0, code, ignoreOwnAliases: false))
            throw new ConflictException("Mã đã được dùng (mã vạch, mã phụ hoặc SKU).");

        var row = new ProductVariantBarcode
        {
            ProductVariantId = variantId,
            Code = code,
            Source = dto.Source,
            PartnerId = dto.PartnerId,
            Note = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim(),
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        };
        db.Set<ProductVariantBarcode>().Add(row);
        await db.SaveChangesAsync(cancellationToken);   // 2 người thêm cùng mã → unique index → 409
        return ToDto(row);
    }

    public async Task RemoveExtraAsync(int variantId, int barcodeId, CancellationToken cancellationToken = default)
    {
        var row = await db.Set<ProductVariantBarcode>().FirstOrDefaultAsync(x => x.Id == barcodeId && x.ProductVariantId == variantId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy mã phụ của biến thể này.");
        db.Remove(row);
        await db.SaveChangesAsync(cancellationToken);
    }

    // Mã của id: thường là chính nó; đã bị nhập tay cho hàng khác → thử biến thể khác của phần số
    private async Task<string> NextInternalAsync(int variantId)
    {
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var code = BarcodeRules.InternalEan13(options.Value.InternalPrefix, variantId, attempt);
            if (!await CodeTakenAsync(variantId, code, ignoreOwnAliases: false))
                return code;
        }
        throw new ConflictException("Không sinh được mã vạch nội bộ chưa dùng, hãy nhập mã tay.");
    }

    private async Task<bool> CodeTakenAsync(int variantId, string code, bool ignoreOwnAliases) =>
        await db.Set<ProductVariants>().AnyAsync(x => x.Id != variantId && (x.Barcode == code || x.SKU == code))
        || await db.Set<ProductVariantBarcode>().AnyAsync(x => x.Code == code && !(ignoreOwnAliases && x.ProductVariantId == variantId));

    private async Task EnsureVariantAsync(int variantId, CancellationToken cancellationToken)
    {
        if (!await db.Set<ProductVariants>().AnyAsync(x => x.Id == variantId, cancellationToken))
            throw new NotFoundException("Không tìm thấy ProductVariant.");
    }

    private static VariantBarcodeDto ToDto(ProductVariantBarcode x) => new()
    {
        BarcodeId = x.Id,
        ProductVariantId = x.ProductVariantId,
        Code = x.Code,
        Source = x.Source,
        PartnerId = x.PartnerId,
        Note = x.Note,
        CreatedAt = x.CreatedAt
    };
}

// Admin: mã phụ + bổ sung mã nội bộ cho variant cũ
[ApiController]
[Route("api/admin/product-variants")]
[Authorize(Roles = "Admin")]
public class VariantBarcodesController(IVariantBarcodeService barcodes) : ControllerBase
{
    [HttpGet("{variantId:int}/barcodes")]
    [ProducesResponseType<List<VariantBarcodeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(int variantId, CancellationToken ct) => Ok(await barcodes.ListExtraAsync(variantId, ct));

    [HttpPost("{variantId:int}/barcodes")]
    [ProducesResponseType<VariantBarcodeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Add(int variantId, AddVariantBarcodeDto dto, CancellationToken ct) => Ok(await barcodes.AddExtraAsync(variantId, dto, ct));

    [HttpDelete("{variantId:int}/barcodes/{barcodeId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(int variantId, int barcodeId, CancellationToken ct)
    {
        await barcodes.RemoveExtraAsync(variantId, barcodeId, ct);
        return NoContent();
    }

    [HttpPost("barcodes/generate-missing")]
    [ProducesResponseType<BarcodeGenerationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GenerateMissing(CancellationToken ct) => Ok(new BarcodeGenerationDto(await barcodes.GenerateMissingAsync(ct)));
}

// Số phiên bản vừa được sinh mã vạch nội bộ
public sealed record BarcodeGenerationDto(int Generated);
