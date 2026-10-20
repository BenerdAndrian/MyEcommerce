public interface ISuperFastShippingService
{
    Task<List<SuperFastItemShippingOptionDto>>
        GetSuperFastOptionsAsync(
            List<OrderItemDto> items,
            UserAddress userAddress,
            IReadOnlyDictionary<int, decimal>? insuredUnitValues = null,
            StockCredit? stockCredit = null);
}