using es;

public interface IShippingMethodService
{
    Task<List<ShippingMethodResponseDto>>
        GetAllShippingMethodsAsync();

    Task UpdateShippingMethodActiveAsync(
        int shippingMethodId);

    Task UpdateShippingMethodDeActiveAsync(
        int shippingMethodId);
    
    Task<ShippingMethod> ValidateShippingMethodAsync(
        int shippingMethodId,
        CheckoutSession session);
}