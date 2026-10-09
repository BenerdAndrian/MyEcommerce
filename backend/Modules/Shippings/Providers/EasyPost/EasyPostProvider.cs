public class EasyPostProvider : IShippingProvider
{
    public string ShippingCode => "EasyPost";
    public readonly HttpClient _httpClient;


    //single parcel
    public async Task<ShippingRateResponse> GetShippingRatesAsync(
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

        if (easyPostResponse == null)
            throw new InvalidOperationException(
                "Không nhận được response từ EasyPost.");

        return new ShippingRateResponse
        {
            ExternalOrderId = null,

            Shipments =
            [
                new ShippingRateShipmentResult
            {
                ShipmentId = easyPostResponse.Id
            }
            ],

            Rates = easyPostResponse.Rates
                .Select(x => new ShippingRateResultClassified
                {
                    Method = ShippingMethodType.NotClassiFied,
                    RateId = x.Id,
                    Service = x.Service,
                    Carrier = x.Carrier,
                    Rate = x.Rate,
                    Currency = x.Currency,
                    DeliveryDays = x.DeliveryDays,
                    DeliveryDateGuaranteed =
                        x.DeliveryDateGuaranteed
                })
                .ToList()
        };
    }

    //multiparcel
    public async Task<ShippingRateResponse> GetMultiParcelShippingRatesAsync(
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

        if (easyPostResponse == null)
            throw new InvalidOperationException(
                "Không nhận được response từ EasyPost.");

        return new ShippingRateResponse
        {
            ExternalOrderId = easyPostResponse.Id,

            Shipments = easyPostResponse.Shipments
                .Select(x => new ShippingRateShipmentResult
                {
                    ShipmentId = x.Id
                })
                .ToList(),

            Rates = easyPostResponse.Rates
                .Select(x => new ShippingRateResultClassified
                {
                    Method = ShippingMethodType.NotClassiFied,
                    RateId = x.Id,
                    Service = x.Service,
                    Carrier = x.Carrier,
                    Rate = x.Rate,
                    Currency = x.Currency,
                    DeliveryDays = x.DeliveryDays,
                    DeliveryDateGuaranteed =
                        x.DeliveryDateGuaranteed
                })
                .ToList()
        };
    }
    //buy label
    public async Task<LabelBoughtResult> BuyLabelAsync(
       BuyLabelRequest request,
       CancellationToken cancellationToken)
    {
        var ExternalShipmentId = request.Parcels[0].ExternalShipmentId;

        var endpoint =
            $"shipments/{ExternalShipmentId}/buy";

        var body = new
        {
            rate = new
            {
                id = request.Parcels[0].ExternalRateId
            }
        };

        var response = await _httpClient.PostAsJsonAsync(
            endpoint,
            body,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var easyPostShipment =
            await response.Content.ReadFromJsonAsync<EasyPostBuyLabelShipmentResponse>(
                cancellationToken);

        if (easyPostShipment == null)
            throw new InvalidOperationException(
                "EasyPost không trả về shipment.");

        return new LabelBoughtResult
        {
            ExternalShipments =
            [
                MapToExternalShipment(
                request.Parcels[0],
                easyPostShipment)
            ]
        };
    }

    public async Task<LabelBoughtResult> BuyMultiParcelLabelAsync(
        BuyLabelRequest request,
        CancellationToken cancellationToken)
    {
        var result = new LabelBoughtResult();

        foreach (var parcel in request.Parcels)
        {
            var endpoint =
                $"orders/{request.ExternalOrderId}/buy";

            var body = new
            {
                rate = new
                {
                    carrier = request.Parcels[0].RequestBody.Carrier,
                    service = request.Parcels[0].RequestBody.Service
                }
            };

            var response = await _httpClient.PostAsJsonAsync(
                endpoint,
                body,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            var easyPostShipment =
                await response.Content.ReadFromJsonAsync<EasyPostBuyLabelShipmentResponse>(
                    cancellationToken);

            if (easyPostShipment == null)
            {
                throw new InvalidOperationException(
                    $"EasyPost không trả về shipment cho parcel {parcel.ParcelId}.");
            }

            result.ExternalShipments.Add(
                MapToExternalShipment(
                    parcel,
                    easyPostShipment));
        }

        return result;
    }
   public async Task<VoidShippingPurchaseResult> VoidMultiShippingPurchaseAsync(
    ShippingPurchaseVoidRequest request,
    CancellationToken cancellationToken)
{
    if (string.IsNullOrWhiteSpace(request.Carrier))
    {
        throw new InvalidOperationException(
            "Không có carrier để refund.");
    }

    if (request.Parcels == null || request.Parcels.Count == 0)
    {
        throw new InvalidOperationException(
            "Không có parcel để refund.");
    }

    var invalidParcels = request.Parcels
        .Where(x => string.IsNullOrWhiteSpace(x.TrackingCode))
        .ToList();

    if (invalidParcels.Count > 0)
    {
        var parcelIds = string.Join(
            ", ",
            invalidParcels.Select(x => x.ParcelId));

        throw new InvalidOperationException(
            $"Các parcel sau không có TrackingCode: {parcelIds}.");
    }

    var trackingCodes = request.Parcels
        .Select(x => x.TrackingCode!)
        .ToList();

    var body = new
    {
        refund = new
        {
            carrier = request.Carrier,
            tracking_codes = trackingCodes
        }
    };

    var response = await _httpClient.PostAsJsonAsync(
        "refunds",
        body,
        cancellationToken);

    response.EnsureSuccessStatusCode();

    var refunds =
        await response.Content.ReadFromJsonAsync<List<EasyPostRefundResponse>>(
            cancellationToken);

    if (refunds == null)
    {
        throw new InvalidOperationException(
            "EasyPost không trả về danh sách refund.");
    }

    var result = new VoidShippingPurchaseResult();

    foreach (var refund in refunds)
    {
        if (string.IsNullOrWhiteSpace(refund.TrackingCode))
        {
            continue;
        }

        var parcel = request.Parcels.FirstOrDefault(
            x => x.TrackingCode == refund.TrackingCode);

        if (parcel == null)
        {
            continue;
        }

        var externalRefund =
            MapToVoidExternalRefund(
                parcel,
                refund);

        result.ExternalRefunds.Add(externalRefund);
    }

    return result;
}

   public async Task<VoidShippingPurchaseResult> VoidSingleShippingPurchaseAsync(
    ShippingPurchaseVoidRequest request,
    CancellationToken cancellationToken)
{
    if (request.Parcels == null || request.Parcels.Count != 1)
    {
        throw new InvalidOperationException(
            "Single shipping purchase phải có đúng 1 parcel.");
    }

    var parcel = request.Parcels[0];

    if (string.IsNullOrWhiteSpace(parcel.ExternalShipmentId))
    {
        throw new InvalidOperationException(
            $"Parcel {parcel.ParcelId} không có ExternalShipmentId.");
    }

    var endpoint =
        $"shipments/{parcel.ExternalShipmentId}/refund";

    var response = await _httpClient.PostAsync(
        endpoint,
        content: null,
        cancellationToken);

    response.EnsureSuccessStatusCode();

    var easyPostShipment =
        await response.Content.ReadFromJsonAsync<EasyPostRefundShipmentResponse>(
            cancellationToken);

    if (easyPostShipment == null)
    {
        throw new InvalidOperationException(
            $"EasyPost không trả về shipment refund cho parcel {parcel.ParcelId}.");
    }

    var externalRefund =
        MapToVoidExternalRefund(
            parcel,
            easyPostShipment);

    return new VoidShippingPurchaseResult
    {
        

        ExternalRefunds =
        [
            externalRefund
        ]
    };
}

    private VoidExternalRefund MapToVoidExternalRefund(
    ParcelShipmentVoidRequest parcel,
    EasyPostRefundShipmentResponse shipment)
{
    return new VoidExternalRefund
    {
        ParcelId = parcel.ParcelId,

        // /shipments/{id}/refund không trả về Refund object
        RefundId = null,

        ExternalShipmentId = shipment.Id,

        TrackingCode = shipment.TrackingCode,

        Status = shipment.RefundStatus,

        Success = shipment.RefundStatus == "refunded"
    };
}

private VoidExternalRefund MapToVoidExternalRefund(
    ParcelShipmentVoidRequest parcel,
    EasyPostRefundResponse refund)
{
    return new VoidExternalRefund
    {
        ParcelId = parcel.ParcelId,

        // /refunds trả về rfnd_xxx
        RefundId = refund.Id,

        ExternalShipmentId = refund.ShipmentId,

        TrackingCode = refund.TrackingCode,

        Status = refund.Status,

        Success = refund.Status == "refunded"
    };
}
    private ExternalShipment MapToExternalShipment(
        ParcelBuyLabelRequest request,
        EasyPostBuyLabelShipmentResponse shipment)
    {
        return new ExternalShipment
        {
            ParcelId = request.ParcelId,

            ExternalShipmentId = shipment.Id,

            ExternalRateId = shipment.SelectedRate?.Id,

            TrackingId = shipment.Tracker?.Id,

            TrackingCode = shipment.TrackingCode
                           ?? shipment.Tracker?.TrackingCode,

            LabelUrl = shipment.PostageLabel?.LabelUrl,

            TrackingUrl = shipment.Tracker?.PublicUrl,

            Carrier = shipment.SelectedRate?.Carrier,

            Service = shipment.SelectedRate?.Service,

            CreatedAt = shipment.CreatedAt,

            Status = MapShipmentStatus(shipment.Status)
        };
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