public class ParcelSplitter : IParcelSplitter
{
    private readonly ParcelMaxDimension _maxDimension;
    private readonly IParcelSpecificationCalculator
        _specificationCalculator;

    public ParcelSplitter(
        ParcelMaxDimension maxDimension,
        IParcelSpecificationCalculator
            specificationCalculator)
    {
        _maxDimension = maxDimension;
        _specificationCalculator =
            specificationCalculator;
    }

    public List<EstimateParcel> Split(
        List<ProductVariantInOrder> items)
    {
        if (items == null || items.Count == 0)
            return [];
        
        var result = new List<EstimateParcel>();
        
        //
        var separateItems = items
            .Where(x => x.IsRequiredSeparateParcel)
            .ToList();

        foreach (var item in separateItems)
        {
            result.AddRange(
                SplitUntilValid([item]));
        }

        var normalItems = items
            .Where(x => !x.IsRequiredSeparateParcel)
            .ToList();

        if (normalItems.Count > 0)
        {
            result.AddRange(
                SplitUntilValid(normalItems));
        }

        return result;
    }

    private List<EstimateParcel> SplitUntilValid(
        List<ProductVariantInOrder> items)
    {
        if (items.Count == 0)
            return [];

        var specs =
            _specificationCalculator
                .Calculate(items);

        if (specs == null)
        {
            return
            [
                CreateMissingPackagingSpecParcel(items)
            ];
        }

        if (!IsNeededForParcelSplitting(specs))
        {
            return
            [
                CreateParcel(
                    items,
                    specs,
                    ParcelEstimateStatus.Normal)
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
                    SplitUntilValid(group));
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
                    SplitUntilValid(group));
            }

            return result;
        }

        return
        [
            CreateParcel(
                items,
                specs,
                ParcelEstimateStatus.Oversized,
                "The estimated parcel exceeds the maximum allowed shipping specification.")
        ];
    }

    private bool IsNeededForParcelSplitting(
        ShippingSpecDto specs)
    {
        return
            specs.TotalHeight >
                _maxDimension.MaxHeight
            ||
            specs.TotalWeight >
                _maxDimension.MaxWeight
            ||
            specs.MaxLength >
                _maxDimension.MaxLength
            ||
            specs.MaxWidth >
                _maxDimension.MaxWidth;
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
        string? message = null)
    {
        return new EstimateParcel
        {
            ParcelEstimationStatus = status,

            ParcelWeight =
                specs.TotalWeight,

            ParcelHeight =
                specs.TotalHeight,

            ParcelWidth =
                specs.MaxWidth,

            ParcelLength =
                specs.MaxLength,

            Message = message,

            OrderItems =
                items
                    .Select(x =>
                        new OrderItemAvailable
                        {
                            productVariantId =
                                x.ProductVariantId,

                            Quantity =
                                x.Quantity
                        })
                    .ToList()
        };
    }

    private static EstimateParcel
        CreateMissingPackagingSpecParcel(
            List<ProductVariantInOrder> items)
    {
        return new EstimateParcel
        {
            ParcelEstimationStatus =
                ParcelEstimateStatus
                    .MissingPackagingSpec,

            Message =
                "Packaging specification is missing for one or more products.",

            OrderItems =
                items
                    .Select(x =>
                        new OrderItemAvailable
                        {
                            productVariantId =
                                x.ProductVariantId,

                            Quantity =
                                x.Quantity
                        })
                    .ToList()
        };
    }
}