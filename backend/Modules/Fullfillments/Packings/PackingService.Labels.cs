using Ecommerce.Application.Interfaces.Services;
using InteractHub.Api.Infrastructure.Redis;

namespace Ecommerce.Application.Services;

// Xác nhận đóng gói, lấy rate (cache Redis 30'), chọn rate, mua label.
// Rate tạm thời chỉ nằm trong Redis; hết hạn thì kho phải lấy rate lại.
public partial class PackingService
{
    private static readonly TimeSpan ShipmentManagementCacheDuration =
        TimeSpan.FromMinutes(30);

    public async Task<ShipmentManagementModelData> ConfirmPackingShipmentAsync(
        int shipmentId,
        CancellationToken cancellationToken)
    {
        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsurePackingEditable(shipment);

        // s15v CC1b: kiện nhận tại cửa hàng không gửi carrier → không cần cân / đo
        var isStorePickup = shipment.CheckoutShippingMethod == ShippingMethodType.StorePickup;

        if (shipment.Parcels.Count == 0)
        {
            throw new BadRequestException(
                "Shipment phải có ít nhất một parcel.");
        }

        foreach (var parcel in shipment.Parcels)
        {
            if (!parcel.ParcelItems.Any(x => x.Quantity > 0))
            {
                throw new BadRequestException(
                    $"Parcel {parcel.Id} không có sản phẩm.");
            }

            if (!isStorePickup &&
                (parcel.ParcelWeight <= 0 ||
                parcel.ParcelHeight <= 0 ||
                parcel.ParcelWidth <= 0 ||
                parcel.ParcelLength <= 0))
            {
                throw new BadRequestException(
                    $"Parcel {parcel.Id} chưa có kích thước/khối lượng, cần nhập spec thực tế.");
            }
        }

        await EnsureScannedIfRequiredAsync(shipment, cancellationToken);

        shipment.ShipmentPackingStatus = ShipmentPackingStatus.PackingConfirmed;
        shipment.UpdatedAt = DateTime.UtcNow;

        foreach (var parcel in shipment.Parcels)
        {
            parcel.Status = ParcelStatus.PackingConfirmed;
        }

        await RecalculateOrderStatusesAsync(
            shipment.OrderWarehouse.OrderId,
            cancellationToken);

        // s15v CC1b: mở phiếu nhận hàng (sẵn sàng + mã + hạn giữ + thông báo) cùng lần lưu này
        if (isStorePickup)
            await _storePickupLifecycle.OnPackedAsync(shipment.OrderWarehouse.Order, shipment, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Parcel đã bị chỉnh tay -> external shipment lúc checkout không còn
        // đúng, lấy rate mới luôn (kiện nhận tại cửa hàng không có rate)
        if (shipment.IsManuallyAdjusted && !isStorePickup)
        {
            return await GetRatesAsync(
                shipmentId,
                cancellationToken);
        }

        return await BuildShipmentManagementAsync(shipment);
    }

    // Lấy rate mới nhất từ provider cho các parcel của shipment và cache lại
    public async Task<ShipmentManagementModelData> GetRatesAsync(
        int shipmentId,
        CancellationToken cancellationToken)
    {
        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsureReadyForLabel(shipment);

        var parcels = shipment.Parcels
            .OrderBy(x => x.Id)
            .ToList();

        var insured = shipment.OrderWarehouse.Order.ShippingInsuranceSelected;

        var parcelSpecs = parcels
            .Select(x => new ParcelSpecDto
            {
                TotalWeight = x.ParcelWeight,
                Height = x.ParcelHeight,
                Width = x.ParcelWidth,
                Length = x.ParcelLength,
                DeclaredValue = insured ? InsuredParcelValue(shipment, x) : null
            })
            .ToList();

        // Shipment after-sale: tuyến riêng (khách → kho hoặc kho → địa chỉ after-sale), cùng định tuyến provider
        var afterSaleRoute =
            await _afterSaleRoutes.ResolveAsync(shipment, cancellationToken);

        ShippingRateResponse rates;

        if (afterSaleRoute != null)
        {
            // Label after-sale khai báo giá trị theo UnitValues của tuyến → báo giá cùng giá trị
            for (var i = 0; i < parcels.Count; i++)
            {
                parcelSpecs[i].DeclaredValue = parcels[i].ParcelItems.Sum(x =>
                    afterSaleRoute.UnitValues.GetValueOrDefault(x.ProductVariantId) * x.Quantity);
            }

            rates = await _shippingRateService.GetRatesForRouteAsync(
                shipment.OrderWarehouse.WarehouseId,
                afterSaleRoute.From,
                afterSaleRoute.To,
                parcelSpecs);
        }
        else
        {
            var deliveryAddress =
                await BuildDeliveryAddressAsync(shipment.OrderWarehouse.Order);

            rates =
                await _shippingAllocationService
                    .GetAndRecalculateLatestShippingRates(
                        deliveryAddress,
                        shipment.OrderWarehouse.Warehouse,
                        parcelSpecs);
        }

        // Provider tạo shipment lúc báo giá (EasyPost) trả external shipment theo đúng thứ tự parcel.
        // Provider tạo đơn lúc mua label (GHN) không có Shipments.
        if (rates.Shipments.Count > 0)
        {
            if (rates.Shipments.Count != parcels.Count)
            {
                throw new BadRequestException(
                    "Số external shipment provider trả về không khớp số parcel.");
            }

            for (var i = 0; i < parcels.Count; i++)
            {
                rates.Shipments[i].ParcelId = parcels[i].Id;
            }
        }

        await _redisService.SetAsync(
            RedisKeys.ShipmentManagement(shipment.Id),
            new ShipmentManagementCache
            {
                ShipmentId = shipment.Id,
                ActualRates = rates,
                SelectedRateId = null,
                RateCalculatedAt = DateTime.UtcNow
            },
            ShipmentManagementCacheDuration);

        return await BuildShipmentManagementAsync(shipment);
    }

    // Kho chọn rate trên FE: lưu vào cache và snapshot lựa chọn vào shipment
    public async Task<ShipmentManagementModelData> SelectShippingRateAsync(
        int shipmentId,
        string rateId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rateId))
        {
            throw new BadRequestException(
                "RateId không được để trống.");
        }

        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsureReadyForLabel(shipment);

        var cache = await GetRateCacheOrThrowAsync(shipment.Id);

        var selectedRate = FindRateOrThrow(cache, rateId);

        cache.SelectedRateId = rateId;

        await _redisService.SetAsync(
            RedisKeys.ShipmentManagement(shipment.Id),
            cache,
            ShipmentManagementCacheDuration);

        shipment.SelectedShippingMethod = selectedRate.Method;
        shipment.SelectedCarrier = selectedRate.Carrier;
        shipment.RateSelectedAt = DateTime.UtcNow;
        shipment.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await BuildShipmentManagementAsync(shipment);
    }

    // Sau khi mua label, shipment bị khóa đóng gói; chỉ còn quản lý vận chuyển
    // Mua label, chống mua trùng / mất label (P0):
    // 1. Giành quyền (UPDATE có điều kiện → PurchaseInProgress, commit ngay): 2 request song song
    //    chỉ 1 request được gọi provider.
    // 2. Lưu ý định (external shipment/rate từng parcel + rate đã chọn) TRƯỚC khi gọi provider.
    // 3. Gọi provider. Provider từ chối rõ ràng (4xx) → trả quyền (Failed), mua lại được.
    //    Lỗi mơ hồ (timeout, 5xx, mất kết nối, response lạ) → giữ PurchaseInProgress.
    // 4. Lưu kết quả. Lưu thất bại sau khi provider đã bán → giữ PurchaseInProgress, log critical.
    // PurchaseInProgress chặn mua lại; xử lý bằng ReconcileLabelPurchaseAsync.
    public async Task<ShipmentManagementModelData> BuyLabelAsync(
        int shipmentId,
        string rateId,
        CancellationToken cancellationToken)
    {
        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsureReadyForLabel(shipment);

        var cache = await GetRateCacheOrThrowAsync(shipment.Id);

        var effectiveRateId =
            string.IsNullOrWhiteSpace(rateId)
                ? cache.SelectedRateId
                : rateId;

        if (string.IsNullOrWhiteSpace(effectiveRateId))
        {
            throw new BadRequestException(
                "Chưa chọn shipping rate.");
        }

        var selectedRate = FindRateOrThrow(cache, effectiveRateId);

        // Shipment after-sale: điều kiện nghiệp vụ trước khi gọi hãng (vd. khách chưa trả phần chênh phí gửi trả)
        if (shipment.AftersaleId != null)
            foreach (var guard in _labelGuards)
                await guard.EnsureCanBuyAsync(shipment, selectedRate, cancellationToken);

        var parcels = shipment.Parcels
            .OrderBy(x => x.Id)
            .ToList();

        // ==========================================
        // BUILD REQUEST
        // ==========================================

        // Mua qua đúng provider đã báo giá rate này (mã shop theo kho)
        var providerCode = LegacyShippingProvider.Resolve(selectedRate.ProviderCode);
        var (provider, providerShopId) =
            await _providerAvailability.GetProviderForWarehouseAsync(
                shipment.OrderWarehouse.WarehouseId,
                providerCode);

        // COD: chốt số tiền thu của từng kiện ở lần mua đầu (mua lại sau void dùng lại); đơn COD chỉ mua vận đơn hãng có thu hộ
        if (shipment.AftersaleId == null && parcels.Any(x => x.CodAmount == null)
            && await _codAmounts.ForOrderOfShipmentAsync(shipment.Id, cancellationToken) is { } codByParcel)
        {
            foreach (var parcel in parcels.Where(x => x.CodAmount == null))
                parcel.CodAmount = codByParcel.GetValueOrDefault(parcel.Id);
        }
        if (parcels.Any(x => x.CodAmount > 0m) && !_codPolicy.SupportsProvider(providerCode))
            throw new BadRequestException(
                "Đơn thanh toán khi nhận hàng: chọn giá của hãng vận chuyển có thu hộ (hãng này không thu tiền hộ).");

        var preCreated =
            provider.RequiresPreCreatedShipments &&
            string.Equals(LegacyShippingProvider.Resolve(cache.ActualRates!.ExternalProviderCode), providerCode, StringComparison.OrdinalIgnoreCase);

        var buyLabelRequest = new BuyLabelRequest
        {
            OrderWarehouseShipmentId = shipment.Id,
            ExternalOrderId = preCreated ? cache.ActualRates!.ExternalOrderId : null,
            ProviderShopId = providerShopId,
            Details = await BuildLabelDetailsAsync(shipment, parcels)
        };

        // Định danh lần mua này (ms Unix): lần mua sau (sau void/thất bại) có mã tham chiếu mới
        var purchaseAttempt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        foreach (var parcel in parcels)
        {
            // EasyPost: shipment tạo lúc báo giá. GHN: mã tham chiếu ổn định (client_order_code) do
            // ta sinh, lưu ở bước ý định để đối soát được khi kết quả mua không rõ ràng.
            string externalShipmentId;

            if (provider.RequiresPreCreatedShipments)
            {
                externalShipmentId =
                    (preCreated
                        ? cache.ActualRates!.Shipments.FirstOrDefault(x => x.ParcelId == parcel.Id)?.ShipmentId
                        : null)
                    ?? throw new BadRequestException(
                        $"Rate đã cache không có parcel {parcel.Id}, vui lòng lấy rates lại.");
            }
            else
            {
                externalShipmentId = provider.BuildParcelReference(shipment.Id, parcel.Id, purchaseAttempt);
            }

            buyLabelRequest.Parcels.Add(new ParcelBuyLabelRequest
            {
                ParcelId = parcel.Id,
                ExternalShipmentId = externalShipmentId,
                ExternalRateId = selectedRate.RateId,
                RequestBody = new LabelBuyRequestBody
                {
                    Carrier = selectedRate.Carrier,
                    Service = selectedRate.Service
                }
            });
        }

        // ==========================================
        // 1. CLAIM
        // ==========================================

        var statusBeforeClaim = shipment.LabelPurchaseStatus;

        if (!await _packingRepository.TryClaimLabelPurchaseAsync(
                shipment.Id,
                cancellationToken))
        {
            throw new ConflictException(
                "Shipment đang được mua label hoặc đã mua label.");
        }

        // ==========================================
        // 2. INTENT (lưu trước khi gọi provider)
        // ==========================================

        OrderWarehouseShipmentProvider shipmentProvider;

        try
        {
            shipmentProvider =
                await GetOrCreateShipmentProviderAsync(shipment, providerCode);

            shipmentProvider.ExternalOrderId =
                buyLabelRequest.ExternalOrderId;

            foreach (var parcelRequest in buyLabelRequest.Parcels)
            {
                var parcelProvider = GetOrCreateParcelProvider(
                    shipmentProvider,
                    parcels.First(x => x.Id == parcelRequest.ParcelId));

                parcelProvider.ExternalShipmentId = parcelRequest.ExternalShipmentId;
                parcelProvider.ExternalRateId = parcelRequest.ExternalRateId;
                parcelProvider.ActualRate = null;
                parcelProvider.Currency = null;
                parcelProvider.TrackingNumber = null;
                parcelProvider.TrackingUrl = null;
                parcelProvider.LabelUrl = null;
            }

            ApplySelectedRate(shipment, selectedRate);

            // Khớp giá trị đã ghi bằng UPDATE claim
            shipment.LabelPurchaseStatus = LabelPurchaseStatus.PurchaseInProgress;
            shipment.UpdatedAt = DateTime.UtcNow;

            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Chưa gọi provider → chắc chắn chưa mua
            await _packingRepository.ReleaseLabelPurchaseClaimAsync(
                shipment.Id,
                statusBeforeClaim,
                CancellationToken.None);

            throw;
        }

        // ==========================================
        // 3. BUY LABEL (gọi provider thật)
        // ==========================================

        LabelBoughtResult result;

        try
        {
            result =
                await _shippingCalculationService.BuyLabelAsync(
                    buyLabelRequest,
                    providerCode,
                    cancellationToken);
        }
        catch (HttpRequestException ex)
            when (ex.StatusCode is { } code && (int)code >= 400 && (int)code < 500)
        {
            // Provider từ chối rõ ràng: không bán label
            await _packingRepository.ReleaseLabelPurchaseClaimAsync(
                shipment.Id,
                LabelPurchaseStatus.Failed,
                CancellationToken.None);

            _logger.LogWarning(
                ex,
                "Provider từ chối mua label cho shipment {ShipmentId} ({StatusCode}).",
                shipment.Id,
                (int)code);

            throw new BadRequestException(
                $"Nhà vận chuyển từ chối mua label ({(int)code}). Vui lòng lấy rates lại.");
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Không xác định được kết quả mua label cho shipment {ShipmentId}; giữ PurchaseInProgress, cần đối soát.",
                shipment.Id);

            throw new ConflictException(
                "Không xác định được kết quả mua label. Shipment đang chờ đối soát, không mua lại trước khi đối soát.");
        }

        // ==========================================
        // 4. LƯU KẾT QUẢ
        // ==========================================

        try
        {
            ApplyLabelResult(
                shipment,
                shipmentProvider,
                parcels,
                result,
                selectedRate.Currency);

            var orderWarehouse =
                await LoadOrderWarehouseOfShipmentAsync(
                    shipment,
                    cancellationToken);

            RecalculateOrderWarehouseSummary(orderWarehouse);

            await RecalculateOrderStatusesAsync(
                orderWarehouse.OrderId,
                cancellationToken);

            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogCritical(
                ex,
                "Provider đã bán label cho shipment {ShipmentId} (external {ExternalIds}) nhưng lưu kết quả thất bại; giữ PurchaseInProgress, cần đối soát.",
                shipment.Id,
                string.Join(",", buyLabelRequest.Parcels.Select(x => x.ExternalShipmentId)));

            throw new ConflictException(
                "Đã mua label ở nhà vận chuyển nhưng lưu kết quả thất bại. Shipment đang chờ đối soát, không mua lại.");
        }

        await _redisService.DeleteAsync(
            RedisKeys.ShipmentManagement(shipment.Id));

        return await BuildShipmentManagementAsync(shipment);
    }

    // Đối soát shipment PurchaseInProgress: hỏi provider (chỉ đọc) các external shipment đã lưu ở bước ý định.
    // Có label cho mọi parcel → ghi nhận như mua thành công. Không parcel nào có label → trả quyền
    // (NotPurchased), được mua lại. Một phần → giữ nguyên, cần xử lý thủ công.
    // Chỉ chạy khi claim đã cũ hơn LabelPurchaseReconcileDelay để không đua với request mua còn đang chạy.
    public async Task<ShipmentManagementModelData> ReconcileLabelPurchaseAsync(
        int shipmentId,
        CancellationToken cancellationToken)
    {
        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        if (shipment.LabelPurchaseStatus != LabelPurchaseStatus.PurchaseInProgress)
        {
            throw new BadRequestException(
                "Shipment không có giao dịch mua label đang chờ đối soát.");
        }

        if (shipment.UpdatedAt > DateTime.UtcNow - LabelPurchaseReconcileDelay)
        {
            throw new ConflictException(
                "Giao dịch mua label vừa bắt đầu, vui lòng đối soát lại sau ít phút.");
        }

        var parcels = shipment.Parcels
            .OrderBy(x => x.Id)
            .ToList();

        // Đối soát qua đúng provider đã ghi ở bước ý định
        var providerCode = LegacyShippingProvider.Resolve(shipment.ShippingProviderCode);
        var (_, providerShopId) =
            await _providerAvailability.GetProviderForWarehouseAsync(
                shipment.OrderWarehouse.WarehouseId,
                providerCode);

        var shipmentProvider =
            await _orderWarehouseShipmentProviderRepository
                .GetByShipmentIdAndProviderAsync(
                    shipment.Id,
                    providerCode);

        var intents = parcels
            .Select(parcel => shipmentProvider?.Parcels
                .FirstOrDefault(x => x.OrderWarehouseShipmentParcelId == parcel.Id))
            .ToList();

        if (shipmentProvider == null ||
            intents.Any(x => x == null || string.IsNullOrWhiteSpace(x.ExternalShipmentId)))
        {
            // Không có ý định đã lưu → provider chưa từng được gọi cho lần claim này
            await _packingRepository.ReleaseLabelPurchaseClaimAsync(
                shipment.Id,
                LabelPurchaseStatus.NotPurchased,
                cancellationToken);

            return await BuildShipmentManagementAsync(
                await GetShipmentForPackingAsync(shipmentId, cancellationToken));
        }

        var lookupRequest = new BuyLabelRequest
        {
            OrderWarehouseShipmentId = shipment.Id,
            ExternalOrderId = shipmentProvider.ExternalOrderId,
            ProviderShopId = providerShopId,
            Parcels = parcels
                .Select((parcel, i) => new ParcelBuyLabelRequest
                {
                    ParcelId = parcel.Id,
                    ExternalShipmentId = intents[i]!.ExternalShipmentId,
                    ExternalRateId = intents[i]!.ExternalRateId ?? string.Empty,
                    RequestBody = new LabelBuyRequestBody
                    {
                        Carrier = shipment.Carrier ?? string.Empty,
                        Service = shipment.Service ?? string.Empty
                    }
                })
                .ToList()
        };

        var found =
            await _shippingCalculationService.LookupPurchasedLabelsAsync(
                lookupRequest,
                providerCode,
                cancellationToken);

        if (found.ExternalShipments.Count == 0)
        {
            await _packingRepository.ReleaseLabelPurchaseClaimAsync(
                shipment.Id,
                LabelPurchaseStatus.NotPurchased,
                cancellationToken);

            _logger.LogWarning(
                "Đối soát shipment {ShipmentId}: provider không có label, trả quyền mua.",
                shipment.Id);

            return await BuildShipmentManagementAsync(
                await GetShipmentForPackingAsync(shipmentId, cancellationToken));
        }

        if (found.ExternalShipments.Count != parcels.Count)
        {
            throw new ConflictException(
                "Chỉ một phần parcel có label ở nhà vận chuyển, cần xử lý thủ công.");
        }

        ApplyLabelResult(
            shipment,
            shipmentProvider,
            parcels,
            found,
            fallbackCurrency: null);

        var orderWarehouse =
            await LoadOrderWarehouseOfShipmentAsync(
                shipment,
                cancellationToken);

        RecalculateOrderWarehouseSummary(orderWarehouse);

        await RecalculateOrderStatusesAsync(
            orderWarehouse.OrderId,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogWarning(
            "Đối soát shipment {ShipmentId}: ghi nhận label đã mua ở provider.",
            shipment.Id);

        await _redisService.DeleteAsync(
            RedisKeys.ShipmentManagement(shipment.Id));

        return await BuildShipmentManagementAsync(shipment);
    }

    private async Task<OrderWarehouseShipmentProvider> GetOrCreateShipmentProviderAsync(
        OrderWarehouseShipment shipment,
        string providerCode)
    {
        // Ghi provider ở bước ý định: đối soát/hủy/tracking dùng lại đúng provider này
        shipment.ShippingProviderCode = providerCode;

        var shipmentProvider =
            await _orderWarehouseShipmentProviderRepository
                .GetByShipmentIdAndProviderAsync(
                    shipment.Id,
                    providerCode);

        if (shipmentProvider == null)
        {
            shipmentProvider = new OrderWarehouseShipmentProvider
            {
                OrderWarehouseShipment = shipment,
                Provider = providerCode
            };

            await _orderWarehouseShipmentProviderRepository
                .AddAsync(shipmentProvider);
        }

        return shipmentProvider;
    }

    // Giá trị khai báo bảo hiểm của kiện (ShippingInsurance): UnitPrice × số lượng, quà tặng = 0
    private static decimal InsuredParcelValue(OrderWarehouseShipment shipment, Parcel parcel)
    {
        var orderItems = shipment.OrderWarehouse.Items
            .Where(x => x.OrderItem != null)
            .Select(x => x.OrderItem)
            .DistinctBy(x => x.Id)
            .ToDictionary(x => x.Id);

        return parcel.ParcelItems.Sum(x =>
            orderItems.TryGetValue(x.OrderItemId, out var item) && !item.IsFreeLine
                ? item.UnitPrice * x.Quantity
                : 0m);
    }

    // Dữ liệu tạo đơn cho provider không tạo shipment lúc báo giá (GHN): người nhận từ snapshot
    // địa chỉ của order, người gửi = kho, kiện + hàng (tên, số lượng, giá thực trả/đơn vị).
    // COD: số tiền thu hộ = Parcel.CodAmount từng kiện (chốt trước khi gọi hàm này); shipment after-sale không thu hộ.
    private async Task<LabelShipmentDetails> BuildLabelDetailsAsync(
        OrderWarehouseShipment shipment,
        List<Parcel> parcels)
    {
        var order = shipment.OrderWarehouse.Order;
        var warehouse = shipment.OrderWarehouse.Warehouse;
        var toCountry = await _countryRepository.GetByIdAsync(order.ShippingCountryId);

        var orderItems = shipment.OrderWarehouse.Items
            .Where(x => x.OrderItem != null)
            .Select(x => x.OrderItem)
            .DistinctBy(x => x.Id)
            .ToDictionary(x => x.Id);

        decimal UnitPaid(int orderItemId) =>
            orderItems.TryGetValue(orderItemId, out var item) && item.Quantity > 0
                ? OrderItemPricing.PaidProductAmount(item) / item.Quantity
                : 0m;

        var afterSaleRoute = await _afterSaleRoutes.ResolveAsync(shipment);

        if (afterSaleRoute != null)
        {
            decimal UnitValue(int productVariantId) =>
                afterSaleRoute.UnitValues.GetValueOrDefault(productVariantId);

            return new LabelShipmentDetails
            {
                FromAddress = afterSaleRoute.From,
                ToAddress = afterSaleRoute.To,
                CodAmount = 0m,
                Parcels = parcels
                    .Select(parcel => new LabelParcelDetails
                    {
                        ParcelId = parcel.Id,
                        Weight = parcel.ParcelWeight,
                        Length = parcel.ParcelLength,
                        Width = parcel.ParcelWidth,
                        Height = parcel.ParcelHeight,
                        DeclaredValue = parcel.ParcelItems.Sum(x => UnitValue(x.ProductVariantId) * x.Quantity),
                        Items = parcel.ParcelItems
                            .Where(x => x.Quantity > 0)
                            .Select(x => new LabelItemDetails
                            {
                                Name = x.ProductVariant?.Product?.ProductName is { Length: > 0 } name
                                    ? name
                                    : $"SKU {x.ProductVariant?.SKU ?? x.ProductVariantId.ToString()}",
                                Code = x.ProductVariant?.SKU,
                                Quantity = x.Quantity,
                                UnitPrice = UnitValue(x.ProductVariantId)
                            })
                            .ToList()
                    })
                    .ToList()
            };
        }

        return new LabelShipmentDetails
        {
            FromAddress = new Address
            {
                Street = warehouse.AddressDetail,
                FirstUnitLocation = warehouse.Province?.FullName ?? warehouse.StateProvince ?? string.Empty,
                SecondUnitLocation = warehouse.Ward?.FullName ?? warehouse.City ?? string.Empty,
                Country = warehouse.Country?.CountryCode ?? string.Empty,
                Zip = warehouse.PostalCode,
                ContactName = warehouse.WarehouseName
            },
            ToAddress = new Address
            {
                Street = order.ShippingAddressDetail,
                FirstUnitLocation = order.ShippingProvinceName ?? order.ShippingStateProvince ?? string.Empty,
                SecondUnitLocation = order.ShippingWardName ?? order.ShippingCity ?? string.Empty,
                Country = toCountry?.CountryCode ?? string.Empty,
                Zip = order.ShippingPostalCode,
                ContactName = order.ReceiverName,
                ContactPhone = order.ReceiverPhone
            },
            // Số tiền hãng thu hộ đã chốt cho từng kiện (CodAmounts); không phải COD = 0
            CodAmount = parcels.Sum(x => x.CodAmount ?? 0m),
            Parcels = parcels
                .Select(parcel => new LabelParcelDetails
                {
                    ParcelId = parcel.Id,
                    Weight = parcel.ParcelWeight,
                    Length = parcel.ParcelLength,
                    Width = parcel.ParcelWidth,
                    Height = parcel.ParcelHeight,
                    // Bảo hiểm theo lựa chọn của khách, cùng giá trị đã dùng để báo giá (0 = không bảo hiểm)
                    DeclaredValue = order.ShippingInsuranceSelected ? InsuredParcelValue(shipment, parcel) : 0m,
                    CodAmount = parcel.CodAmount ?? 0m,
                    Items = parcel.ParcelItems
                        .Where(x => x.Quantity > 0)
                        .Select(x => new LabelItemDetails
                        {
                            Name = x.ProductVariant?.Product?.ProductName is { Length: > 0 } name
                                ? name
                                : $"SKU {x.ProductVariant?.SKU ?? x.ProductVariantId.ToString()}",
                            Code = x.ProductVariant?.SKU,
                            Quantity = x.Quantity,
                            UnitPrice = UnitPaid(x.OrderItemId)
                        })
                        .ToList()
                })
                .ToList()
        };
    }

    private static OrderWarehouseShipmentParcelProvider GetOrCreateParcelProvider(
        OrderWarehouseShipmentProvider shipmentProvider,
        Parcel parcel)
    {
        var parcelProvider = shipmentProvider.Parcels
            .FirstOrDefault(x =>
                x.OrderWarehouseShipmentParcelId == parcel.Id);

        if (parcelProvider == null)
        {
            parcelProvider = new OrderWarehouseShipmentParcelProvider
            {
                OrderWarehouseShipmentProvider = shipmentProvider,
                Parcel = parcel
            };

            shipmentProvider.Parcels.Add(parcelProvider);
        }

        return parcelProvider;
    }

    // Snapshot rate kho đã chọn (lưu cùng ý định mua, dùng lại khi đối soát)
    private static void ApplySelectedRate(
        OrderWarehouseShipment shipment,
        ShippingRateResultClassified selectedRate)
    {
        shipment.ActualDeliveryDays = selectedRate.DeliveryDays;
        shipment.ActualDeliveryDateGuaranteed = selectedRate.DeliveryDateGuaranteed;
        shipment.SelectedShippingMethod = selectedRate.Method;
        shipment.SelectedCarrier = selectedRate.Carrier;
        shipment.RateSelectedAt ??= DateTime.UtcNow;
        shipment.FulfillmentShippingMethodName = selectedRate.Method.ToString();
        shipment.Carrier = selectedRate.Carrier;
        shipment.Service = selectedRate.Service;
    }

    // Ghi label provider trả về (mua hoặc đối soát) vào parcel/provider mapping/shipment
    private static void ApplyLabelResult(
        OrderWarehouseShipment shipment,
        OrderWarehouseShipmentProvider shipmentProvider,
        List<Parcel> parcels,
        LabelBoughtResult result,
        string? fallbackCurrency)
    {
        if (result?.ExternalShipments == null ||
            result.ExternalShipments.Count == 0)
        {
            throw new InvalidOperationException(
                "Provider không trả về thông tin label.");
        }

        var returnedParcelIds = result.ExternalShipments
            .Select(x => x.ParcelId)
            .ToHashSet();

        if (!returnedParcelIds.SetEquals(parcels.Select(x => x.Id)))
        {
            throw new InvalidOperationException(
                "Danh sách parcel provider trả về không khớp với shipment.");
        }

        foreach (var externalShipment in result.ExternalShipments)
        {
            var parcel = parcels.First(x => x.Id == externalShipment.ParcelId);
            var parcelProvider = GetOrCreateParcelProvider(shipmentProvider, parcel);

            parcelProvider.ExternalShipmentId = externalShipment.ExternalShipmentId;
            parcelProvider.ExternalRateId = externalShipment.ExternalRateId;
            parcelProvider.ActualRate = externalShipment.Rate;
            parcelProvider.Currency = externalShipment.Currency;
            parcelProvider.Carrier = externalShipment.Carrier;
            parcelProvider.Service = externalShipment.Service;
            parcelProvider.TrackingNumber = externalShipment.TrackingCode;
            parcelProvider.TrackingUrl = externalShipment.TrackingUrl;
            parcelProvider.LabelUrl = externalShipment.LabelUrl;

            parcel.Status = ParcelStatus.LabelPurchased;
        }

        var firstExternal = result.ExternalShipments
            .OrderBy(x => x.ParcelId)
            .First();

        shipment.ActualShippingRate =
            result.ExternalShipments.Sum(x => x.Rate);

        shipment.ActualShippingCurrency =
            result.ExternalShipments
                .Select(x => x.Currency)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .SingleOrDefault()
            ?? fallbackCurrency;

        shipment.Carrier = firstExternal.Carrier ?? shipment.Carrier;
        shipment.Service = firstExternal.Service ?? shipment.Service;

        // Shipment nhiều parcel: tracking/label của parcel đầu, chi tiết từng
        // parcel nằm ở provider mapping
        shipment.TrackingCode = firstExternal.TrackingCode;
        shipment.LabelUrl = firstExternal.LabelUrl;

        shipment.LabelPurchaseStatus = LabelPurchaseStatus.Purchased;
        shipment.LabelPurchasedAt = DateTime.UtcNow;
        shipment.UpdatedAt = DateTime.UtcNow;
    }

    // =========================================================
    // HELPERS
    // =========================================================

    // Lấy rate/mua label: đã confirm đóng gói và chưa có label hợp lệ
    private static void EnsureReadyForLabel(
        OrderWarehouseShipment shipment)
    {
        EnsureOrderReadyForPacking(shipment.OrderWarehouse.Order);

        // s15v CC1a: kiện nhận tại cửa hàng không có carrier → không báo giá / mua vận đơn
        if (shipment.CheckoutShippingMethod == ShippingMethodType.StorePickup)
            throw new BadRequestException("Đơn nhận tại cửa hàng không cần vận đơn; đóng gói xong chờ khách đến nhận.");

        if (shipment.ShipmentPackingStatus !=
            ShipmentPackingStatus.PackingConfirmed)
        {
            throw new BadRequestException(
                "Shipment chưa được xác nhận đóng gói.");
        }

        if (shipment.LabelPurchaseStatus == LabelPurchaseStatus.Purchased)
        {
            throw new BadRequestException(
                "Shipment đã mua label.");
        }

        if (shipment.LabelPurchaseStatus == LabelPurchaseStatus.PurchaseInProgress)
        {
            throw new ConflictException(
                "Shipment đang được mua label hoặc chờ đối soát.");
        }

        if (shipment.Parcels.Count == 0)
        {
            throw new BadRequestException(
                "Shipment phải có kiện hàng mới lấy rate được.");
        }
    }

    private async Task<ShipmentManagementCache> GetRateCacheOrThrowAsync(
        int shipmentId)
    {
        var cache =
            await _redisService.GetAsync<ShipmentManagementCache>(
                RedisKeys.ShipmentManagement(shipmentId));

        if (cache?.ActualRates == null || cache.ShipmentId != shipmentId)
        {
            throw new BadRequestException(
                "Shipping rates đã hết hạn. Vui lòng lấy rates lại.");
        }

        return cache;
    }

    private static ShippingRateResultClassified FindRateOrThrow(
        ShipmentManagementCache cache,
        string rateId)
    {
        return cache.ActualRates!.Rates
                .FirstOrDefault(x => x.RateId == rateId)
            ?? throw new BadRequestException(
                "Shipping rate không tồn tại hoặc đã hết hạn.");
    }

    // Địa chỉ giao hàng dựng từ snapshot trên order (không dùng UserAddress
    // hiện tại vì user có thể đã sửa/xóa địa chỉ sau khi đặt hàng)
    private async Task<UserAddress> BuildDeliveryAddressAsync(es.Order order)
    {
        var country =
            await _countryRepository.GetByIdAsync(order.ShippingCountryId)
            ?? throw new BadRequestException(
                "Order thiếu quốc gia giao hàng, không lấy được rate.");

        return new UserAddress
        {
            UserId = OrderCustomer.RequireUserId(order),
            ReceiverName = order.ReceiverName,
            ReceiverPhone = order.ReceiverPhone,
            CountryId = country.Id,
            Country = country,
            StateProvince = order.ShippingStateProvince,
            City = order.ShippingCity,
            PostalCode = order.ShippingPostalCode,
            ProvinceName = order.ShippingProvinceName!,
            WardName = order.ShippingWardName!,
            AddressDetail = order.ShippingAddressDetail,
            Latitude = order.UserAddressLatitude,
            Longitude = order.UserAddressLongitude
        };
    }

    private async Task<ShipmentManagementModelData> BuildShipmentManagementAsync(
        OrderWarehouseShipment shipment)
    {
        var cache =
            await _redisService.GetAsync<ShipmentManagementCache>(
                RedisKeys.ShipmentManagement(shipment.Id));

        var providers =
            await _orderWarehouseShipmentProviderRepository
                .GetByShipmentIdAsync(shipment.Id);

        var shipmentProvider = providers
            .FirstOrDefault(x => x.Provider == LegacyShippingProvider.Resolve(shipment.ShippingProviderCode));

        return new ShipmentManagementModelData
        {
            OrderWarehouseId = shipment.OrderWarehouseId,
            ShipmentId = shipment.Id,
            TrackingNumber = shipment.TrackingCode,
            LabelUrl = shipment.LabelUrl,
            IsManuallyAdjusted = shipment.IsManuallyAdjusted,
            AvailableRates = cache?.ActualRates,
            PurchasedRate =
                shipment.LabelPurchaseStatus == LabelPurchaseStatus.Purchased
                    ? BuildPurchasedRate(shipmentProvider, shipment)
                    : null,
            CheckoutRate = new CheckoutShippingInfoDto
            {
                Method = shipment.CheckoutShippingMethod,
                Carrier = shipment.CheckoutCarrier,
                Service = shipment.CheckoutService,
                DeliveryDays = shipment.CheckoutDeliveryDays,
                Rate = shipment.CheckoutShippingCost,
                Currency = shipment.CheckoutShippingCurrency,
                DeliveryDateGuaranteed = shipment.CheckoutDeliveryDateGuaranteed
            },
            WarehouseName = shipment.OrderWarehouse.Warehouse?.WarehouseName,
            ShippingAddress = shipment.OrderWarehouse.Order?.ShippingAddress,
            Parcels = MapParcels(shipment),
            LabelPurchasedAt = shipment.LabelPurchasedAt,
            ShippingStatus = shipment.Status
        };
    }

    private static PurchasedShippingRateDto? BuildPurchasedRate(
        OrderWarehouseShipmentProvider? shipmentProvider,
        OrderWarehouseShipment shipment)
    {
        var purchasedParcels = shipmentProvider?.Parcels
            .Where(x =>
                x.ActualRate.HasValue &&
                !string.IsNullOrEmpty(x.ExternalRateId))
            .ToList();

        if (purchasedParcels == null || purchasedParcels.Count == 0)
        {
            return null;
        }

        return new PurchasedShippingRateDto
        {
            ExternalOrderId = shipmentProvider!.ExternalOrderId,
            Method =
                shipment.SelectedShippingMethod
                ?? shipment.CheckoutShippingMethod
                ?? ShippingMethodType.NotClassiFied,
            Carrier = shipment.Carrier ?? string.Empty,
            Service = shipment.Service ?? string.Empty,
            Rate = purchasedParcels.Sum(x => x.ActualRate ?? 0),
            Currency = shipment.ActualShippingCurrency ?? string.Empty,
            DeliveryDays = shipment.ActualDeliveryDays,
            DeliveryDateGuaranteed = shipment.ActualDeliveryDateGuaranteed ?? false,
            Parcels = purchasedParcels
                .Select(x => new PurchasedParcelRateDto
                {
                    ParcelId = x.OrderWarehouseShipmentParcelId,
                    ExternalShipmentId = x.ExternalShipmentId,
                    ExternalRateId = x.ExternalRateId!,
                    Rate = x.ActualRate ?? 0,
                    Currency = x.Currency ?? string.Empty,
                    Carrier = x.Carrier ?? string.Empty,
                    Service = x.Service ?? string.Empty,
                    TrackingNumber = x.TrackingNumber,
                    TrackingUrl = x.TrackingUrl,
                    LabelUrl = x.LabelUrl
                })
                .ToList()
        };
    }
}
