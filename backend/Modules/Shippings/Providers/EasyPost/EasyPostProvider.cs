public class EasyPostProvider : IShippingProvider
{
    public string ShippingCode => "EasyPost";

    // EasyPost test account trả 0 rate cho tuyến nội địa Việt Nam (live probe session 7): không giả định
    // EasyPost phục vụ VN→VN chỉ vì adapter tồn tại. Tuyến quốc tế giữ cho EasyPost.
    public bool SupportsRoute(string fromCountryCode, string toCountryCode) =>
        !(string.Equals(fromCountryCode, "VN", StringComparison.OrdinalIgnoreCase) &&
          string.Equals(toCountryCode, "VN", StringComparison.OrdinalIgnoreCase));

    public bool IsConfigured => _httpClient.DefaultRequestHeaders.Authorization != null;
    public readonly HttpClient _httpClient;

    // Body JSON buffer sẵn (có Content-Length). PostAsJsonAsync gửi chunked (không Content-Length) và
    // EasyPost đọc thành body rỗng: 422 "shipment cannot be blank" (phát hiện khi gọi API test thật, session 7)
    private Task<HttpResponseMessage> PostJsonAsync<T>(
        string requestUri,
        T body,
        CancellationToken cancellationToken = default)
    {
        var content = new StringContent(
            System.Text.Json.JsonSerializer.Serialize(body),
            System.Text.Encoding.UTF8,
            "application/json");

        return _httpClient.PostAsync(requestUri, content, cancellationToken);
    }

    // Typed HttpClient (AddHttpClient<EasyPostProvider>): thiếu constructor này thì DI không tạo được
    // provider → checkout và UnpaidOrderExpiryWorker lỗi 500 (phát hiện khi chạy app, session 6)
    public EasyPostProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }


    //single parcel
    public async Task<ShippingRateResponse> GetShippingRatesAsync(
     CreateShippingRateDto request)
    {
        var easyPostRequest = MapToEasyPostRequest(request);

        var response = await PostJsonAsync(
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

        var response = await PostJsonAsync(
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

        var response = await PostJsonAsync(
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

    // Multi-parcel: 1 lần mua cho cả EasyPost order (mua lặp theo parcel = order đã mua → lỗi sau khi
    // đã bị tính tiền). EasyPost trả shipments theo đúng thứ tự parcel đã gửi lúc lấy rate.
    public async Task<LabelBoughtResult> BuyMultiParcelLabelAsync(
        BuyLabelRequest request,
        CancellationToken cancellationToken)
    {
        var body = new
        {
            carrier = request.Parcels[0].RequestBody.Carrier,
            service = request.Parcels[0].RequestBody.Service
        };

        var response = await PostJsonAsync(
            $"orders/{request.ExternalOrderId}/buy",
            body,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var easyPostOrder =
            await response.Content.ReadFromJsonAsync<EasyPostBuyLabelOrderResponse>(
                cancellationToken)
            ?? throw new InvalidOperationException(
                "EasyPost không trả về order.");

        return MapOrderShipments(request, easyPostOrder);
    }

    // Đối soát: đọc lại (GET, không mua) xem các external shipment đã có label chưa.
    // Chỉ trả parcel đã có label (postage_label hoặc tracking_code).
    public async Task<LabelBoughtResult> LookupPurchasedLabelsAsync(
        BuyLabelRequest request,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.ExternalOrderId))
        {
            var easyPostOrder =
                await _httpClient.GetFromJsonAsync<EasyPostBuyLabelOrderResponse>(
                    $"orders/{request.ExternalOrderId}",
                    cancellationToken)
                ?? throw new InvalidOperationException(
                    "EasyPost không trả về order.");

            return MapOrderShipments(request, easyPostOrder, purchasedOnly: true);
        }

        var result = new LabelBoughtResult();

        foreach (var parcel in request.Parcels)
        {
            var easyPostShipment =
                await _httpClient.GetFromJsonAsync<EasyPostBuyLabelShipmentResponse>(
                    $"shipments/{parcel.ExternalShipmentId}",
                    cancellationToken)
                ?? throw new InvalidOperationException(
                    $"EasyPost không trả về shipment {parcel.ExternalShipmentId}.");

            if (HasLabel(easyPostShipment))
                result.ExternalShipments.Add(MapToExternalShipment(parcel, easyPostShipment));
        }

        return result;
    }

    private LabelBoughtResult MapOrderShipments(
        BuyLabelRequest request,
        EasyPostBuyLabelOrderResponse easyPostOrder,
        bool purchasedOnly = false)
    {
        if (easyPostOrder.Shipments.Count != request.Parcels.Count)
        {
            throw new InvalidOperationException(
                "Số shipment EasyPost trả về không khớp số parcel.");
        }

        var result = new LabelBoughtResult();

        for (var i = 0; i < request.Parcels.Count; i++)
        {
            var easyPostShipment = easyPostOrder.Shipments[i];

            if (purchasedOnly && !HasLabel(easyPostShipment))
                continue;

            result.ExternalShipments.Add(
                MapToExternalShipment(request.Parcels[i], easyPostShipment));
        }

        return result;
    }

    private static bool HasLabel(EasyPostBuyLabelShipmentResponse shipment) =>
        shipment.PostageLabel != null ||
        !string.IsNullOrWhiteSpace(shipment.TrackingCode);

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

    var response = await PostJsonAsync(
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

        Success = IsVoided(shipment.RefundStatus)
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

        Success = IsVoided(refund.Status)
    };
}
    // Quy tắc user (2026-10-22): hãng đã nhận yêu cầu hủy (submitted) = label đã hủy, mua lại được;
    // tiền hoàn về sau (USPS duyệt vài ngày). rejected / not_applicable / null = chưa hủy.
    internal static bool IsVoided(string? refundStatus) =>
        refundStatus is "submitted" or "refunded";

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

            Rate = decimal.TryParse(
                shipment.SelectedRate?.Rate,
                System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture,
                out var rate)
                ? rate
                : 0m,

            Currency = shipment.SelectedRate?.Currency ?? string.Empty,

            CreatedAt = shipment.CreatedAt ?? DateTime.UtcNow,

            Status = MapShipmentStatus(shipment.Status)
        };
    }

    // Map trạng thái shipment/tracker của EasyPost sang ShipmentStatus nội bộ.
    // Vừa mua label (chưa có tracking) → PickUpScheduled.
    private static ShipmentStatus MapShipmentStatus(string? status)
    {
        return status?.ToLowerInvariant() switch
        {
            "in_transit" => ShipmentStatus.InTransit,
            "out_for_delivery" => ShipmentStatus.OutForDelivery,
            "available_for_pickup" => ShipmentStatus.OutForDelivery,
            "delivered" => ShipmentStatus.Delivered,
            "return_to_sender" => ShipmentStatus.Returned,
            "failure" => ShipmentStatus.DeliveryFailed,
            "error" => ShipmentStatus.DeliveryFailed,
            "cancelled" => ShipmentStatus.Cancelled,
            _ => ShipmentStatus.PickUpScheduled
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

                Parcel = ToEasyPostParcel(request.ParcelSpec[0])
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
                        Parcel = ToEasyPostParcel(parcel)
                    })
                    .ToList()
            }
        };
    }

    // Spec nội bộ: gram + cm (PackagingSpec/Parcel). EasyPost Parcel: ounce + inch. Làm tròn LÊN 0.1
    // để không khai thiếu cân nặng/kích thước (carrier tính phụ phí khi khai thiếu).
    private const decimal GramsPerOunce = 28.349523125m;
    private const decimal CentimetersPerInch = 2.54m;

    internal static EasyPostParcel ToEasyPostParcel(ParcelSpecDto spec) => new()
    {
        Length = RoundUpToTenth(spec.Length / CentimetersPerInch),
        Width = RoundUpToTenth(spec.Width / CentimetersPerInch),
        Height = RoundUpToTenth(spec.Height / CentimetersPerInch),
        Weight = RoundUpToTenth(spec.TotalWeight / GramsPerOunce)
    };

    private static decimal RoundUpToTenth(decimal value) =>
        Math.Ceiling(value * 10m) / 10m;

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