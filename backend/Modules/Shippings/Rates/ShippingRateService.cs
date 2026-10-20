// Lấy rate qua provider phù hợp với kho + tuyến (IShippingProviderAvailability), không hardcode
// provider: VN→VN qua provider nội địa kho đã bật (GHN), quốc tế qua EasyPost. Mỗi rate mang
// ProviderCode để mua label/đối soát/hủy đúng provider. Provider lỗi chỉ làm mất rate của nó
// (log), không có provider nào → không có rate (checkout fail closed).
public class ShippingRateService : IShippingRateService
{
    private readonly IShippingCalculationService
        _shippingCalculationService;
    private readonly ICurrencyConverter _currencyConverter;
    private readonly IShippingProviderAvailability _providerAvailability;
    private readonly ICountriesRepository _countriesRepository;
    private readonly ILogger<ShippingRateService> _logger;

    public ShippingRateService(
        IShippingCalculationService shippingCalculationService,
        ICurrencyConverter currencyConverter,
        IShippingProviderAvailability providerAvailability,
        ICountriesRepository countriesRepository,
        ILogger<ShippingRateService> logger)
    {
        _shippingCalculationService =
            shippingCalculationService;
        _currencyConverter = currencyConverter;
        _providerAvailability = providerAvailability;
        _countriesRepository = countriesRepository;
        _logger = logger;
    }

    public async Task<ShippingRateResponse>
        GetRatesForShipment(
            UserAddress userAddress,
            Warehouse warehouse,
            List<ParcelSpecDto> parcelSpecs)
    {
        var fromCountryCode =
            warehouse.Country?.CountryCode
            ?? await CountryCodeAsync(warehouse.CountryId);

        var createShippingRateDto =
            new CreateShippingRateDto
            {
                ToAddress = ToAddress(userAddress),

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

                    Country = fromCountryCode!,

                    Zip =
                        warehouse.PostalCode,

                    ContactName = warehouse.WarehouseName
                },

                ParcelSpec = parcelSpecs
            };

        return await GetRoutedRatesAsync(warehouse.Id, createShippingRateDto);
    }

    public Task<ShippingRateResponse> GetRatesForRouteAsync(
        int warehouseId,
        Address from,
        Address to,
        List<ParcelSpecDto> parcelSpecs) =>
        GetRoutedRatesAsync(warehouseId, new CreateShippingRateDto
        {
            FromAddress = from,
            ToAddress = to,
            ParcelSpec = parcelSpecs
        });

    public async Task<List<List<FulfillmentShipments>>>
        GetShippingRatesAsync(
            List<List<FulfillmentShipments>> fulfillmentShipments,
            UserAddress toAddress,
            IReadOnlyDictionary<int, decimal>? insuredUnitValues = null)
    {
        var anyRate = false;
        var addressRejected = false;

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
                            toAddress,
                            insuredUnitValues);

                    request.FromAddress.Country =
                        fulfillmentParcel.Warehouse.CountryCode
                        ?? await CountryCodeAsync(fulfillmentParcel.Warehouse.CountryId)
                        ?? string.Empty;

                    var response =
                        await GetRoutedRatesAsync(
                            fulfillmentParcel.Warehouse.WarehouseID,
                            request);

                    await ConvertRatesToOrderCurrencyAsync(response);

                    fulfillmentParcel.ShippingReponse =
                        response;

                    anyRate |= response.Rates.Count > 0;
                    addressRejected |= response.AddressRejected;
                }
            }
        }

        // Báo giá cho địa chỉ khách: không còn rate nào và lý do là địa chỉ → khách sửa được, báo đúng lỗi.
        // Còn rate (provider/kho khác) thì để luồng gọi xử lý như cũ (fail closed nếu thiếu cho item nào).
        if (!anyRate && addressRejected)
            throw new BadRequestException(ShippingAddressRejectedException.CustomerMessage);

        return fulfillmentShipments;
    }

    // Gọi mọi provider kho dùng được cho tuyến và gộp rate. Shipment tạo sẵn (EasyPost) chỉ lấy từ
    // 1 provider và gắn ExternalProviderCode để không dùng nhầm cho rate của provider khác.
    private async Task<ShippingRateResponse> GetRoutedRatesAsync(
        int warehouseId,
        CreateShippingRateDto request)
    {
        var merged = new ShippingRateResponse();

        var providers = await _providerAvailability.GetProvidersForRouteAsync(
            warehouseId,
            request.FromAddress.Country,
            request.ToAddress.Country);

        if (providers.Count == 0)
        {
            _logger.LogWarning(
                "Kho {WarehouseId} không có provider vận chuyển cho tuyến {From} -> {To}.",
                warehouseId,
                request.FromAddress.Country,
                request.ToAddress.Country);

            return merged;
        }

        foreach (var (provider, shopId) in providers)
        {
            request.ProviderShopId = shopId;

            ShippingRateResponse response;

            try
            {
                response = await _shippingCalculationService.GetShippingRatesAsync(
                    request,
                    provider.ShippingCode);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
            {
                merged.AddressRejected |= ex is ShippingAddressRejectedException;

                _logger.LogWarning(
                    ex,
                    "Provider {Provider} không trả được rate cho kho {WarehouseId}.",
                    provider.ShippingCode,
                    warehouseId);
                continue;
            }

            foreach (var rate in response.Rates)
                rate.ProviderCode = provider.ShippingCode;

            merged.Rates.AddRange(response.Rates);

            if (provider.RequiresPreCreatedShipments &&
                merged.ExternalProviderCode == null &&
                response.Shipments.Count > 0)
            {
                merged.ExternalProviderCode = provider.ShippingCode;
                merged.ExternalOrderId = response.ExternalOrderId;
                merged.Shipments = response.Shipments;
            }
        }

        request.ProviderShopId = null;
        return merged;
    }

    private async Task<string?> CountryCodeAsync(int countryId) =>
        (await _countriesRepository.GetByIdAsync(countryId))?.CountryCode;

    private static Address ToAddress(UserAddress userAddress) =>
        new()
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
                userAddress.PostalCode,

            ContactName = userAddress.ReceiverName,
            ContactPhone = userAddress.ReceiverPhone
        };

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
            UserAddress toAddress,
            IReadOnlyDictionary<int, decimal>? insuredUnitValues)
    {
        return new CreateShippingRateDto
        {
            ToAddress = ToAddress(toAddress),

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
                    // Mã ISO (trước đây gửi tên quốc gia); GetShippingRatesAsync bù khi DTO chưa có
                    fulfillmentParcel.Warehouse.CountryCode ?? string.Empty,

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
                            x.ParcelSpecDto.Length,

                        DeclaredValue = InsuredParcelValue(x.Items, insuredUnitValues)
                    })
                    .ToList()
        };
    }

    public static decimal? InsuredParcelValue(
        IEnumerable<FulfillmentItem> items,
        IReadOnlyDictionary<int, decimal>? insuredUnitValues)
    {
        if (insuredUnitValues == null)
            return null;

        return items.Sum(x => insuredUnitValues.GetValueOrDefault(x.ProductVariantId) * x.Quantity);
    }
}