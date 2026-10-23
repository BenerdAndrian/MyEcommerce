public class ParcelSplitter : IParcelSplitter
{
    private readonly IParcelSystemConfigRepository _parcelSystemConfigRepository;
    private readonly IParcelSpecificationCalculator
        _specificationCalculator;

    public ParcelSplitter(
        IParcelSystemConfigRepository parcelSystemConfigRepository,
        IParcelSpecificationCalculator
            specificationCalculator)
    {
        _parcelSystemConfigRepository = parcelSystemConfigRepository;
        _specificationCalculator =
            specificationCalculator;
    }

    public async Task<List<EstimateParcel>> SplitAsync(
        List<ProductVariantInOrder> items)
    {
        var parcelSystemConfig =
            await _parcelSystemConfigRepository.GetCurrentAsync();

        if (parcelSystemConfig == null)
            throw new BadRequestException("admin chưa config max spec cho parcel");

        if (items == null || items.Count == 0)
            return [];

        var result = new List<EstimateParcel>();

        var sameShipmentMethodItems = items.GroupBy(x => x.Classifications);
        foreach (var itemGroup in sameShipmentMethodItems)
        {
            var shipmentMethod = itemGroup.Key;

            // s15r: hàng đóng hộp theo add-on có giới hạn N cái / kiện → kiện riêng, đầy trước (10, 4 → 4 + 4 + 2);
            // mỗi phần vẫn tách tiếp nếu vượt giới hạn kiện
            var cappedItems = itemGroup
                .Where(x => x.PackagingSpec?.MaxUnitsPerParcel is > 0)
                .ToList();
            foreach (var item in cappedItems)
            {
                foreach (var chunk in AddOnPackagingRules.ChunkQuantity(item.Quantity, item.PackagingSpec!.MaxUnitsPerParcel!.Value))
                    result.AddRange(SplitUntilValid([CloneWithQuantity(item, chunk)], shipmentMethod, parcelSystemConfig));
            }

            var separateItems = itemGroup
           .Where(x => x.IsRequiredSeparateParcel && !cappedItems.Contains(x))
           .ToList();

            foreach (var item in separateItems)
            {
                result.AddRange(
                    SplitUntilValid([item],shipmentMethod,parcelSystemConfig));
            }

            var normalItems = itemGroup
                .Where(x => !x.IsRequiredSeparateParcel && !cappedItems.Contains(x))
                .ToList();

            if (normalItems.Count > 0)
            {
                result.AddRange(
                    SplitUntilValid(normalItems,shipmentMethod,parcelSystemConfig));
            }
        }
        //


        return result;
    }

    private List<EstimateParcel> SplitUntilValid(
        List<ProductVariantInOrder> items,ParcelClassification ShipmentMethod,ParcelSystemConfig maxParcelSpec)
    {
        if (items.Count == 0)
            return [];

        var specs =
            _specificationCalculator
                .Calculate(items);

        if (specs == null)
        {
          throw new BadRequestException("sản phẩm chưa cấu hình thông số đóng gói.");
        }

        if (!IsNeededForParcelSplitting(specs,maxParcelSpec))
        {
            return
            [
                CreateParcel(
                    items,
                    specs,
                    ParcelEstimateStatus.Normal,ShipmentMethod)
            ];
        }

        var variantCount = items
            .Select(x => x.ProductVariantId)
            .Distinct()
            .Count();

        if (variantCount > 1)
        {
            var result =
                new List<EstimateParcel>();

            var groups =
                SplitByProductVariant(items);

            foreach (var group in groups)
            {
                result.AddRange(
                    SplitUntilValid(group,ShipmentMethod,maxParcelSpec));
            }

            return result;
        }

        var item = items[0];

        if (item.Quantity > 1)
        {
            var result =
                new List<EstimateParcel>();

            var groups =
                SplitQuantity(items);

            foreach (var group in groups)
            {
                result.AddRange(
                    SplitUntilValid(group,ShipmentMethod,maxParcelSpec));
            }

            return result;
        }

        return
        [
            CreateParcel(
                items,
                specs,
                ParcelEstimateStatus.Oversized,ShipmentMethod,
                "The estimated parcel exceeds the maximum allowed shipping specification.")
        ];
    }

    private bool IsNeededForParcelSplitting(
        ShippingSpecDto specs,ParcelSystemConfig maxParcelspec)
    {
        return ParcelLimitRules.ExceedsLimits(
            specs.TotalHeight,
            specs.TotalWeight,
            specs.MaxLength,
            specs.MaxWidth,
            maxParcelspec);
    }

    private List<List<ProductVariantInOrder>>
        SplitByProductVariant(
            List<ProductVariantInOrder> items)
    {
        return items
            .GroupBy(x => x.ProductVariantId)
            .Select(x => x.ToList())
            .ToList();
    }

    private List<List<ProductVariantInOrder>>
        SplitQuantity(
            List<ProductVariantInOrder> items)
    {
        var item = items[0];

        var firstQuantity =
            item.Quantity / 2;

        var secondQuantity =
            item.Quantity - firstQuantity;

        return
        [
            [
                CloneWithQuantity(
                    item,
                    firstQuantity)
            ],
            [
                CloneWithQuantity(
                    item,
                    secondQuantity)
            ]
        ];
    }

    private static ProductVariantInOrder
        CloneWithQuantity(
            ProductVariantInOrder item,
            int quantity)
    {
        return new ProductVariantInOrder
        {
            ProductVariantId =
                item.ProductVariantId,

            ProductID =
                item.ProductID,

            SKU =
                item.SKU,

            Price =
                item.Price,

            Quantity =
                quantity,

            Classifications = item.Classifications,

            IsRequiredSeparateParcel =
                item.IsRequiredSeparateParcel,

            PackagingSpec =
                item.PackagingSpec
        };
    }

    private static EstimateParcel CreateParcel(
        List<ProductVariantInOrder> items,
        ShippingSpecDto specs,
        ParcelEstimateStatus status,
        ParcelClassification ShipmentMethod,
        string? message = null)
    {
        return new EstimateParcel
        {

            ParcelWeight =
                specs.TotalWeight,

            ParcelHeight =
                specs.TotalHeight,

            ParcelWidth =
                specs.MaxWidth,

            ParcelLength =
                specs.MaxLength,
            
            Classification = ShipmentMethod,

            Message = message,

            EstimateStatus = status,

            EstimatedItems =
                items
                    .Select(x =>
                        new EstimateParcelItem
                        {
                            ProductId =
                                x.ProductID,

                            ProductVariantId =
                                x.ProductVariantId,

                            Quantity =
                                x.Quantity,

                            UnitWeight =
                                x.PackagingSpec?.Weight ?? 0m
                        })
                    .ToList()
        };
    }

  
    
}