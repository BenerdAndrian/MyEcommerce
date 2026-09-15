public interface IParcelSplitter
{
    List<EstimateParcel> Split(
        List<ProductVariantInOrder> items);
}