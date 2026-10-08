public class ShippingRateService : IShippingRateService
{
    private readonly IShippingCalculationService
        _shippingCalculationService;

    public ShippingRateService(
        IShippingCalculationService shippingCalculationService)
    {
        _shippingCalculationService =
            shippingCalculationService;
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
                        userAddress.Province.FullName
                        ?? userAddress.StateProvince,

                    SecondUnitLocation =
                        userAddress.Ward.FullName
                        ?? userAddress.City,

                    Country =
                        userAddress.Country.CountryCode,

                    Zip =
                        userAddress.PostalCode
                },

                FromAddress = new Address
                {
                    Street = warehouse.AddressDetail,

                    FirstUnitLocation =
                        warehouse.Province.FullName
                        ?? warehouse.StateProvince,

                    SecondUnitLocation =
                        warehouse.Ward.FullName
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

                    fulfillmentParcel.ShippingReponse =
                        response;
                }
            }
        }

        return fulfillmentShipments;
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
                    toAddress.Province.FullName
                    ?? toAddress.StateProvince,

                SecondUnitLocation =
                    toAddress.Ward.FullName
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