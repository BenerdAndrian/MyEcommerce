public class ShippingRateService : IShippingRateService
{
    private readonly IShippingCalculationService
        _shippingCalculationService;
    private readonly ICurrencyConverter _currencyConverter;
    private readonly ILogger<ShippingRateService> _logger;

    public ShippingRateService(
        IShippingCalculationService shippingCalculationService,
        ICurrencyConverter currencyConverter,
        ILogger<ShippingRateService> logger)
    {
        _shippingCalculationService =
            shippingCalculationService;
        _currencyConverter = currencyConverter;
        _logger = logger;
    }

    public async Task<ShippingRateResponse>
        GetRatesForShipment(
            UserAddress userAddress,
            Warehouse warehouse,
            List<ParcelSpecDto> parcelSpecs)
    {
        var createShippingRateDto =
            new CreateShippingRateDto
            {
                ToAddress = new Address
                {
                    Street = userAddress.AddressDetail,

                    FirstUnitLocation =
                        userAddress.ProvinceName
                        ?? userAddress.StateProvince,

                    SecondUnitLocation =
                        userAddress.WardName
                        ?? userAddress.City,

                    Country =
                        userAddress.Country.CountryCode,

                    Zip =
                        userAddress.PostalCode
                },

                // Province/Ward của warehouse là FK tuỳ chọn (kho ngoài VN, kho seed): dùng text khi null
                FromAddress = new Address
                {
                    Street = warehouse.AddressDetail,

                    FirstUnitLocation =
                        warehouse.Province?.FullName
                        ?? warehouse.StateProvince,

                    SecondUnitLocation =
                        warehouse.Ward?.FullName
                        ?? warehouse.City,

                    Country =
                        warehouse.Country.CountryCode,

                    Zip =
                        warehouse.PostalCode
                },

                ParcelSpec = parcelSpecs
            };

        return await _shippingCalculationService
            .GetShippingRatesAsync(
                createShippingRateDto,
                "EasyPost");
    }

    public async Task<List<List<FulfillmentShipments>>>
        GetShippingRatesAsync(
            List<List<FulfillmentShipments>> fulfillmentShipments,
            UserAddress toAddress)
    {
        foreach (var shipmentGroup in fulfillmentShipments)
        {
            foreach (var shipment in shipmentGroup)
            {
                foreach (var fulfillmentParcel
                    in shipment.FulfillmentParcels)
                {
                    var request =
                        BuildShippingRateRequest(
                            fulfillmentParcel,
                            toAddress);

                    var response =
                        await _shippingCalculationService
                            .GetShippingRatesAsync(
                                request,
                                "EasyPost");

                    await ConvertRatesToOrderCurrencyAsync(response);

                    fulfillmentParcel.ShippingReponse =
                        response;
                }
            }
        }

        return fulfillmentShipments;
    }

    // Rate tính tiền cho khách (checkout/đặt hàng) phải cùng tiền tệ với order.
    // Rate không có tỷ giá hợp lệ bị loại (fail closed): allocation thiếu rate cho method
    // đó sẽ bị bỏ qua, không bao giờ cộng thẳng tiền USD vào tổng VND.
    private async Task ConvertRatesToOrderCurrencyAsync(
        ShippingRateResponse response)
    {
        var orderCurrency = _currencyConverter.BaseCurrency;
        var converted = new List<ShippingRateResultClassified>();

        foreach (var rate in response.Rates)
        {
            var conversion = await _currencyConverter.TryConvertAsync(
                rate.Rate,
                rate.Currency,
                orderCurrency);

            if (conversion == null)
            {
                _logger.LogWarning(
                    "Bỏ rate {RateId} ({Carrier} {Service}): không có tỷ giá hợp lệ {From} -> {To}.",
                    rate.RateId,
                    rate.Carrier,
                    rate.Service,
                    rate.Currency,
                    orderCurrency);

                continue;
            }

            rate.ApplyConversion(conversion);
            converted.Add(rate);
        }

        response.Rates = converted;
    }

    private static CreateShippingRateDto
        BuildShippingRateRequest(
            FulfillmentParcel fulfillmentParcel,
            UserAddress toAddress)
    {
        return new CreateShippingRateDto
        {
            ToAddress = new Address
            {
                Street =
                    toAddress.AddressDetail,

                FirstUnitLocation =
                    toAddress.ProvinceName
                    ?? toAddress.StateProvince,

                SecondUnitLocation =
                    toAddress.WardName
                    ?? toAddress.City,

                Country =
                    toAddress.Country.CountryCode,

                Zip =
                    toAddress.PostalCode
            },

            FromAddress = new Address
            {
                Street =
                    fulfillmentParcel.Warehouse.AddressDetail,

                FirstUnitLocation =
                    fulfillmentParcel.Warehouse.ProvinceName
                    ?? fulfillmentParcel.Warehouse.StateProvince,

                SecondUnitLocation =
                    fulfillmentParcel.Warehouse.WardName
                    ?? fulfillmentParcel.Warehouse.City,

                Country =
                    fulfillmentParcel.Warehouse.CountryName,

                Zip =
                    fulfillmentParcel.Warehouse.PostalCode
            },

            ParcelSpec =
                fulfillmentParcel.Parcels
                    .Select(x => new ParcelSpecDto
                    {
                        TotalWeight =
                            x.ParcelSpecDto.TotalWeight,

                        Height =
                            x.ParcelSpecDto.Height,

                        Width =
                            x.ParcelSpecDto.Width,

                        Length =
                            x.ParcelSpecDto.Length
                    })
                    .ToList()
        };
    }
}