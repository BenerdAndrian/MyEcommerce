using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

// Ưu đãi đang chạy của sản phẩm (user 2026-11-05): thẻ sản phẩm hiện nhãn (-10%, Quà tặng, Freeship…), trang sản phẩm hiện
// điều kiện + phần thưởng ("mua từ 10 gói tặng 1 móc khóa") để khách biết mua thêm bao nhiêu thì được.
// Chỉ khuyến mãi TỰ ĐỘNG (không cần mã) của kênh online — cùng truy vấn ứng viên với PromotionEngine
// (IPromotionRepository.GetCandidatePromotions: đang bật, trong thời gian, còn lượt). Giá cuối cùng vẫn do engine tính ở giỏ / checkout.
public class ProductOfferDto
{
    public int ProductId { get; set; }
    public List<OfferDto> Offers { get; set; } = [];
}

public class OfferDto
{
    public int PromotionId { get; set; }
    public string Name { get; set; } = "";
    public DateTime? EndsAt { get; set; }
    // "product" = đối tượng là sản phẩm / phiên bản / danh mục / tag của sản phẩm này; "order" = ưu đãi theo giá trị đơn
    public string Scope { get; set; } = "product";
    // Chỉ một số phiên bản (đối tượng là phiên bản); null = mọi phiên bản
    public List<int>? VariantIds { get; set; }
    public RuleLogicalOperator Logic { get; set; }
    public List<OfferConditionDto> Conditions { get; set; } = [];
    public List<OfferRewardDto> Rewards { get; set; } = [];
}

public class OfferConditionDto
{
    public PromotionRuleType Type { get; set; }
    public PromotionOperator Operator { get; set; }
    public decimal Value { get; set; }
}

public class OfferRewardDto
{
    public PromotionRewardTypes Type { get; set; }
    public RewardApplicationScope? ApplicationScope { get; set; }
    public decimal? Value { get; set; }
    public decimal? MaxDiscount { get; set; }
    public string? GiftName { get; set; }
    public int? GiftQuantity { get; set; }
    public GiftMode GiftMode { get; set; }
    public bool GiftRepeatPerMultiple { get; set; }
}

public sealed record OfferProduct(int ProductId, IReadOnlyCollection<int> VariantIds, int CategoryId, IReadOnlyCollection<int> TagIds);

public static class ProductOfferRules
{
    // Đối tượng khuyến mãi khớp sản phẩm (cùng ý nghĩa với PromotionEngine.IsTargetMatched)
    public static bool Matches(PromotionTarget target, OfferProduct product) => target.TargetType switch
    {
        PromotionTargetType.Product => target.ProductId == product.ProductId,
        PromotionTargetType.ProductVariant => target.ProductVariantId is int v && product.VariantIds.Contains(v),
        PromotionTargetType.Category => target.CategoryId == product.CategoryId,
        PromotionTargetType.Tag => target.TagId is int t && product.TagIds.Contains(t),
        _ => false
    };

    // Ưu đãi của một sản phẩm: khuyến mãi có đối tượng khớp → "product" (kèm phiên bản nếu chỉ áp phiên bản);
    // không có đối tượng mà có điều kiện tổng đơn → "order"; điều kiện chỉ theo hạng thành viên → bỏ (không nói được cho khách lạ)
    public static OfferDto? For(Promotion promotion, OfferProduct product, IReadOnlyDictionary<int, string> giftNames)
    {
        var targets = promotion.PromotionTargets ?? [];
        string scope;
        List<int>? variantIds = null;
        if (targets.Count > 0)
        {
            var matched = targets.Where(x => Matches(x, product)).ToList();
            if (matched.Count == 0)
                return null;
            scope = "product";
            if (matched.All(x => x.TargetType == PromotionTargetType.ProductVariant))
                variantIds = matched.Select(x => x.ProductVariantId!.Value).Distinct().ToList();
        }
        else if ((promotion.PromotionRules ?? []).Any(x => x.PromotionRuleType == PromotionRuleType.OrderSubTotal))
            scope = "order";
        else
            return null;

        return new OfferDto
        {
            PromotionId = promotion.Id,
            Name = promotion.PromotionName,
            EndsAt = promotion.EndedAt,
            Scope = scope,
            VariantIds = variantIds,
            Logic = promotion.RuleLogicalOperator ?? RuleLogicalOperator.And,
            Conditions = (promotion.PromotionRules ?? [])
                .Select(x => new OfferConditionDto
                {
                    Type = x.PromotionRuleType,
                    Operator = x.PromotionOperator,
                    Value = decimal.TryParse(x.Value, System.Globalization.NumberStyles.Number,
                        System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0m
                })
                .ToList(),
            Rewards = (promotion.PromotionRewards ?? [])
                .Select(x => new OfferRewardDto
                {
                    Type = x.PromotionRewardTypes,
                    ApplicationScope = x.RewardApplicationScope,
                    Value = x.Value,
                    MaxDiscount = x.MaxDiscountAmount,
                    GiftName = x.PromotionRewardTypes == PromotionRewardTypes.Gifting && x.ProductId is int p
                        ? giftNames.GetValueOrDefault(p)
                        : null,
                    GiftQuantity = x.Quantity,
                    GiftMode = x.GiftMode,
                    GiftRepeatPerMultiple = x.GiftRepeatPerMultiple
                })
                .ToList()
        };
    }
}

public interface IProductOfferService
{
    Task<List<ProductOfferDto>> ForProductsAsync(IReadOnlyCollection<int> productIds, CancellationToken ct = default);
}

public sealed class ProductOfferService(StoreDbContext db, IPromotionRepository promotions) : IProductOfferService
{
    public const int MaxProducts = 60;

    public async Task<List<ProductOfferDto>> ForProductsAsync(IReadOnlyCollection<int> productIds, CancellationToken ct = default)
    {
        var ids = productIds.Distinct().Take(MaxProducts).ToList();
        if (ids.Count == 0)
            return [];

        var products = await db.Set<Product>().AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.CategoryID,
                Variants = x.ProductVariants.Where(v => v.IsActive).Select(v => v.Id).ToList(),
                Tags = x.ProductTags.Select(t => t.TagId).ToList()
            })
            .ToListAsync(ct);
        var offerProducts = products.Select(x => new OfferProduct(x.Id, x.Variants, x.CategoryID, x.Tags)).ToList();

        var candidates = await promotions.GetCandidatePromotions(offerProducts
            .SelectMany(p => p.VariantIds.DefaultIfEmpty(0).Select(v => new PromotionTargetItem
            {
                ProductId = p.ProductId, ProductVariantId = v, CategoryId = p.CategoryId, TagIds = p.TagIds.ToList(), Quantity = 1
            }))
            .ToList());

        var giftProductIds = candidates.SelectMany(x => x.PromotionRewards)
            .Where(x => x.PromotionRewardTypes == PromotionRewardTypes.Gifting && x.ProductId.HasValue)
            .Select(x => x.ProductId!.Value).Distinct().ToList();
        var giftNames = await db.Set<Product>().AsNoTracking()
            .Where(x => giftProductIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.ProductName, ct);

        return offerProducts
            .Select(product => new ProductOfferDto
            {
                ProductId = product.ProductId,
                Offers = candidates
                    .OrderByDescending(x => x.Priority).ThenBy(x => x.Id)
                    .Select(x => ProductOfferRules.For(x, product, giftNames))
                    .OfType<OfferDto>()
                    .ToList()
            })
            .ToList();
    }
}

[ApiController]
[Route("api/promotions/product-offers")]
public class ProductOfferController(IProductOfferService offers) : ControllerBase
{
    // GET api/promotions/product-offers?productIds=1&productIds=2 — công khai (cửa hàng), tối đa 60 sản phẩm / lần
    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<List<ProductOfferDto>>> Get([FromQuery] List<int> productIds, CancellationToken ct) =>
        Ok(await offers.ForProductsAsync(productIds, ct));
}
