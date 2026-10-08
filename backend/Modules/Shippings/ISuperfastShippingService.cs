public interface ISuperFastShippingService
{
    Task<List<SuperFastItemShippingOptionDto>>
        GetSuperFastOptionsAsync(
            List<OrderItemDto> items,
            UserAddress userAddress);
}