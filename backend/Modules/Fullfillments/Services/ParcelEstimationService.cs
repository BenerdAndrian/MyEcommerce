public class ParcelEstimationService
    : IParcelEstimationService
{
    private readonly IProductVariantRepository
        _productVariantRepository;

    private readonly IParcelSplitter
        _parcelSplitter;

    public ParcelEstimationService(
        IProductVariantRepository productVariantRepository,
        IParcelSplitter parcelSplitter)
    {
        _productVariantRepository =
            productVariantRepository;

        _parcelSplitter =
            parcelSplitter;
    }

    public async Task<List<EstimateParcel>> EstimateAsync(
        List<OrderItemAvailable> items)
    {
        if (items == null || items.Count == 0)
            return [];

        var productVariantIds = items
            .Select(x => x.productVariantId)
            .Distinct()
            .ToList();

        var productVariants =
            await _productVariantRepository
                .GetAllProductVariantByIdsAsync(productVariantIds);

        var productVariantInOrders =
            productVariants
                .Select(variant =>
                {
                    var orderItem =
                        items.FirstOrDefault(
                            x =>
                                x.productVariantId ==
                                variant.Id);

                    if (orderItem == null)
                        return null;

                    return new ProductVariantInOrder
                    {
                        ProductVariantId =
                            variant.Id,

                        ProductID =
                            variant.ProductID,

                        SKU =
                            variant.SKU,

                        Price =
                            variant.Price,

                        Quantity =
                            orderItem.Quantity,
                        
                         Classifications= orderItem.Classification,

                        IsRequiredSeparateParcel =
                            variant.IsRequiredSeparateParcel,

                        PackagingSpec =
                            variant.PackagingSpec
                    };
                })
                .Where(x => x != null)
                .Cast<ProductVariantInOrder>()
                .ToList();

        return await _parcelSplitter.SplitAsync(
            productVariantInOrders);
    }
    
   
}