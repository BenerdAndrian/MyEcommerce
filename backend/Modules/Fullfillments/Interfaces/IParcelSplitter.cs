public interface IParcelSplitter
{
    Task<List<EstimateParcel>> SplitAsync(
        List<ProductVariantInOrder> items);
}
