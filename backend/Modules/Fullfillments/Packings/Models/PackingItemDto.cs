public class PackingItemDto
{
    public int ProductId { get; set; }

    public int ProductVariantId { get; set; }

    public string Sku { get; set; } = null!;

    public string ProductName { get; set; } = null!;

    public string? ImageUrl { get; set; }

    public List<OptionValueDto> OptionValues { get; set; } = [];

    //giữ price để phục vụ COD, giá này là đã áp dụng mọi promotion(auto/applied) và chia ra theo quantity

    public decimal PromotionUnitPrice { get; set; }


    public int AllocatedQuantity { get; set; }

    public int PackedQuantity { get; set; }

    public int RemainingQuantity { get; set; }

    public string ShippingPreference { get; set; } = null!;

    // s15r: ghi chú của khách cho dòng hàng (thay ItemMessage cũ không ai gán)
    public string? CustomerNote { get; set; }

    // s15r phase 3: add-on kho phải làm cho dòng này (khắc, gói quà…) + chữ khách nhập
    public List<PackingAddOnDto> AddOns { get; set; } = [];

    public List<PromotionSnapshotDto> AutoPromotions { get; set; } = [];

    public List<PromotionSnapshotDto> UserAppliedPromotions { get; set; } = [];

    public List<GiftSnapshotDto> Gifts { get; set; } = [];
}

// s15r phase 3: add-on của dòng trên phiếu đóng gói (từ bản chụp OrderItemAddOn)
public class PackingAddOnDto
{
    public string Name { get; set; } = "";
    public string? ChoiceLabel { get; set; }
    public string? Text { get; set; }
    public int ChargeQuantity { get; set; }
    public bool IsPersonalised { get; set; }

    public static List<PackingAddOnDto> From(es.OrderItem? item) =>
        item?.AddOns
            .OrderBy(x => x.Id)
            .Select(x => new PackingAddOnDto
            {
                Name = x.Name,
                ChoiceLabel = x.ChoiceLabel,
                Text = x.Text,
                ChargeQuantity = x.ChargeQuantity,
                IsPersonalised = x.IsPersonalised
            })
            .ToList() ?? [];
}
