public class EasyPostProvider : IShippingProvider
{
    public string ShippingCode => "EasyPost";
    public readonly HttpClient _httpClient;


    public async Task<List<ShippingRateResult>> GetShippingRatesAsync(
     CreateShippingRateDto request)
    {
        var easyPostRequest = MapToEasyPostRequest(request);

        var response = await _httpClient.PostAsJsonAsync(
            "shipments",
            easyPostRequest);

        response.EnsureSuccessStatusCode();

        var easyPostResponse =
            await response.Content
                .ReadFromJsonAsync<EasyPostShipmentResponse>();

        return easyPostResponse!.Rates
            .Select(x => new ShippingRateResult
            {
                Service = x.Service,
                Carrier = x.Carrier,
                Rate = x.Rate,
                Currency = x.Currency,
                DeliveryDays = x.DeliveryDays,
                DeliveryDateGuaranteed = x.DeliveryDateGuaranteed
            })
            .ToList();
    }

   public async Task<List<ShippingRateResult>> GetMultiParcelShippingRatesAsync(
    CreateShippingRateDto request)
{
    var easyPostRequest = MapToEasyPostOrderRequest(request);

    var response = await _httpClient.PostAsJsonAsync(
        "orders",
        easyPostRequest);

    response.EnsureSuccessStatusCode();

    var easyPostResponse =
        await response.Content
            .ReadFromJsonAsync<EasyPostOrderResponse>();

    return easyPostResponse!.Rates
        .Select(x => new ShippingRateResult
        {
            Service = x.Service,
            Carrier = x.Carrier,
            Rate = x.Rate,
            Currency = x.Currency,
            DeliveryDays = x.DeliveryDays,
            DeliveryDateGuaranteed = x.DeliveryDateGuaranteed
        })
        .ToList();
}


    private EasyPostCreateShipmentRequest MapToEasyPostRequest(
        CreateShippingRateDto request)
    {
        return new EasyPostCreateShipmentRequest
        {
            Shipment = new EasyPostShipment
            {
                ToAddress = MapAddress(request.ToAddress),

                FromAddress = MapAddress(request.FromAddress),

                Parcel = new EasyPostParcel
                {
                    Length = request.ParcelSpec[0].Length,
                    Width = request.ParcelSpec[0].Width,
                    Height = request.ParcelSpec[0].Height,
                    Weight = request.ParcelSpec[0].TotalWeight
                }
            }
        };
    }

    private EasyPostCreateOrderRequest MapToEasyPostOrderRequest(
        CreateShippingRateDto request)
    {
        return new EasyPostCreateOrderRequest
        {
            Order = new EasyPostOrder
            {
                ToAddress = MapAddress(request.ToAddress),

                FromAddress = MapAddress(request.FromAddress),

                Shipments = request.ParcelSpec
                    .Select(parcel => new EasyPostOrderShipment
                    {
                        Parcel = new EasyPostParcel
                        {
                            Length = parcel.Length,
                            Width = parcel.Width,
                            Height = parcel.Height,
                            Weight = parcel.TotalWeight
                        }
                    })
                    .ToList()
            }
        };
    }

    private EasyPostAddress MapAddress(Address address)
    {
        return address.Country switch
        {
            "US" => new EasyPostAddress
            {
                Street1 = address.Street,
                State = address.FirstUnitLocation,
                City = address.SecondUnitLocation,
                Zip = address.Zip,
                Country = address.Country
            },

            "VN" => new EasyPostAddress
            {
                Street1 = $"{address.Street}, {address.SecondUnitLocation}",
                City = address.FirstUnitLocation,
                Zip = address.Zip,
                Country = address.Country
            },

            _ => throw new NotSupportedException(
                $"Country '{address.Country}' is not supported.")
        };
    }

}