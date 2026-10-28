using es;

// s15v CC1a (design/store-fulfilment.md §9): đơn online nhận tại cửa hàng. Luật thuần, một chỗ ghi lên đơn:
// cách nhận + cửa hàng; "địa chỉ giao" snapshot = địa chỉ cửa hàng (màn hình đơn / hóa đơn / báo cáo đọc như đơn giao),
// người nhận = người khách khai ở checkout.
public static class OrderPickupRules
{
    public static void Apply(Order order, PickupStoreSnapshot store, string? contactName, string? contactPhone)
    {
        order.FulfilmentMethod = FulfilmentMethod.StorePickup;
        order.PickupStoreId = store.StoreId;
        order.ReceiverName = string.IsNullOrWhiteSpace(contactName)
            ? throw new BadRequestException("Thiếu tên người nhận tại cửa hàng.")
            : contactName.Trim();
        order.ReceiverPhone = string.IsNullOrWhiteSpace(contactPhone)
            ? throw new BadRequestException("Thiếu số điện thoại người nhận tại cửa hàng.")
            : contactPhone.Trim();
        order.ShippingAddress = $"Nhận tại cửa hàng {store.Name}: {store.Address}";
        order.ShippingAddressDetail = store.AddressDetail;
        order.ShippingCountryId = store.CountryId;
        order.ShippingStateProvince = store.StateProvince;
        order.ShippingCity = store.City;
        order.ShippingPostalCode = store.PostalCode;
        order.ShippingProvinceName = store.ProvinceName;
        order.ShippingWardName = store.WardName;
        order.UserAddressLatitude = store.Latitude;
        order.UserAddressLongitude = store.Longitude;
    }
}
