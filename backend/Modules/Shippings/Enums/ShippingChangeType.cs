public enum ShippingChangeType
{
    ShippingMethodNotFound,
    ShippingMethodUnavailable,

    ShippingRateChanged,

    // Giá ship trong checkout đã cũ → rebuild pipeline lấy lại rates từ provider
    ShippingRateExpired,

    ShippingConfigurationChanged
}