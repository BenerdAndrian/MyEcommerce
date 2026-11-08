// Một chỗ chuyển địa chỉ của hệ thống sang Address gửi nhà vận chuyển (báo giá, mua nhãn, after-sale). Trước đây mỗi luồng tự
// dựng Address từ kho / sổ địa chỉ / đơn / snapshot nên dễ lệch nhau (thiếu số điện thoại, thiếu tọa độ...).
// Tên tỉnh / phường ưu tiên danh mục 2 cấp (Province / Ward), không có thì dùng chữ (kho ngoài VN, dữ liệu cũ).
public static class ShippingAddresses
{
    public static Address FromWarehouse(Warehouse warehouse) => new()
    {
        Street = warehouse.AddressDetail,
        FirstUnitLocation = warehouse.Province?.FullName ?? warehouse.StateProvince ?? string.Empty,
        SecondUnitLocation = warehouse.Ward?.FullName ?? warehouse.City ?? string.Empty,
        Country = warehouse.Country?.CountryCode ?? string.Empty,
        Zip = warehouse.PostalCode,
        ContactName = warehouse.WarehouseName,
        ContactPhone = warehouse.ContactPhone,
        Latitude = warehouse.Latitude,
        Longitude = warehouse.Longitude
    };

    public static Address FromWarehouse(WarehouseResponseDto warehouse) => new()
    {
        Street = warehouse.AddressDetail,
        FirstUnitLocation = warehouse.ProvinceName ?? warehouse.StateProvince ?? string.Empty,
        SecondUnitLocation = warehouse.WardName ?? warehouse.City ?? string.Empty,
        Country = warehouse.CountryCode ?? string.Empty,
        Zip = warehouse.PostalCode,
        ContactName = warehouse.WarehouseName,
        ContactPhone = warehouse.ContactPhone,
        Latitude = warehouse.Latitude,
        Longitude = warehouse.Longitude
    };

    public static Address FromUserAddress(UserAddress address) => new()
    {
        Street = address.AddressDetail,
        FirstUnitLocation = address.ProvinceName ?? address.StateProvince ?? string.Empty,
        SecondUnitLocation = address.WardName ?? address.City ?? string.Empty,
        Country = address.Country.CountryCode,
        Zip = address.PostalCode,
        ContactName = address.ReceiverName,
        ContactPhone = address.ReceiverPhone,
        Latitude = address.Latitude,
        Longitude = address.Longitude
    };

    // Địa chỉ giao đã chụp trên đơn (không đọc lại sổ địa chỉ: khách có thể đã sửa)
    public static Address FromOrder(es.Order order, string? countryCode) => new()
    {
        Street = order.ShippingAddressDetail,
        FirstUnitLocation = order.ShippingProvinceName ?? order.ShippingStateProvince ?? string.Empty,
        SecondUnitLocation = order.ShippingWardName ?? order.ShippingCity ?? string.Empty,
        Country = countryCode ?? string.Empty,
        Zip = order.ShippingPostalCode,
        ContactName = order.ReceiverName,
        ContactPhone = order.ReceiverPhone,
        Latitude = order.UserAddressLatitude,
        Longitude = order.UserAddressLongitude
    };

    public static Address FromSnapshot(AfterSaleAddressSnapshot snapshot, string countryCode) => new()
    {
        Street = snapshot.AddressDetail,
        FirstUnitLocation = snapshot.ProvinceName ?? snapshot.StateProvince ?? string.Empty,
        SecondUnitLocation = snapshot.WardName ?? snapshot.City ?? string.Empty,
        Country = countryCode,
        Zip = snapshot.PostalCode,
        ContactName = snapshot.ReceiverName,
        ContactPhone = snapshot.PhoneNumber,
        Latitude = snapshot.Latitude,
        Longitude = snapshot.Longitude
    };
}
