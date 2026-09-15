public interface IParcelEstimationService
{
    Task<List<EstimateParcel>> EstimateAsync(
        List<OrderItemAvailable> items);
}