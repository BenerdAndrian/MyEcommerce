using System.Text.Json;
using ef;
using Microsoft.EntityFrameworkCore;

// s15v: vận đơn của phiếu điều chuyển qua nhà vận chuyển (TransferShippingEntities.cs). Dùng lại báo giá theo tuyến
// (IShippingRateService.GetRatesForRouteAsync: provider kho đi bật + phục vụ tuyến) và mua / đối soát label
// (IShippingCalculationService) như after-sale; chỉ phần sở hữu vận đơn là của phiếu điều chuyển.
public interface ITransferShippingService
{
    Task<TransferShippingDto> GetAsync(int transferId, CancellationToken ct = default);
    Task<TransferShippingDto> QuoteAsync(int transferId, TransferRatesRequestDto dto, CancellationToken ct = default);
    Task<TransferShippingDto> BuyLabelAsync(int transferId, TransferBuyLabelDto dto, CancellationToken ct = default);
    Task<TransferShippingDto> ReconcileAsync(int transferId, CancellationToken ct = default);
    Task<TransferShippingDto> VoidLabelAsync(int transferId, CancellationToken ct = default);
}

public sealed class TransferShippingService(
    StoreDbContext db,
    IStockOperators operators,
    ICurrentUserService currentUser,
    IShippingRateService rates,
    IShippingCalculationService labels,
    IShippingProviderAvailability availability,
    IShippingProviderFactory providers,
    IParcelEstimationService estimator,
    TimeProvider timeProvider,
    ILogger<TransferShippingService> logger) : ITransferShippingService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task<TransferShippingDto> GetAsync(int transferId, CancellationToken ct = default)
    {
        var transfer = await LoadTransferAsync(transferId, ct);
        if (!currentUser.IsInRole("Admin") && !await operators.CanOperateAsync(transfer.FromWarehouseId, ct) && !await operators.CanOperateAsync(transfer.ToWarehouseId, ct))
            throw new NotFoundException("Không tìm thấy phiếu điều chuyển.");
        return await BuildAsync(transferId, ct);
    }

    // Kho đi lấy giá: kiện (nhập tay hoặc ước tính từ packaging spec) + giá trị khai báo theo giá vốn → báo giá các provider
    public async Task<TransferShippingDto> QuoteAsync(int transferId, TransferRatesRequestDto dto, CancellationToken ct = default)
    {
        var transfer = await LoadTransferAsync(transferId, ct);
        await operators.EnsureCanOperateAsync(transfer.FromWarehouseId, ct);
        var shipment = await db.Set<StockTransferShipment>().Include(x => x.Parcels).SingleOrDefaultAsync(x => x.StockTransferId == transferId, ct);
        TransferShippingRules.EnsureCanQuote(transfer, shipment);

        var costs = await AverageCostsAsync(transfer.Lines.Select(x => x.ProductVariantId).ToList(), ct);
        var parcels = dto.Parcels is { Count: > 0 } manual
            ? ManualParcels(manual, transfer.Lines)
            : await EstimateParcelsAsync(transfer.Lines, ct);
        foreach (var parcel in parcels)
            parcel.DeclaredValue = Items(parcel).Sum(x => costs.GetValueOrDefault(x.VariantId) * x.Quantity);

        var (from, to) = await AddressesAsync(transfer, ct);
        var response = await rates.GetRatesForRouteAsync(transfer.FromWarehouseId, from, to, parcels.Select(x => new ParcelSpecDto
        {
            TotalWeight = x.Weight, Length = x.Length, Width = x.Width, Height = x.Height, DeclaredValue = x.DeclaredValue
        }).ToList());
        if (response.Rates.Count == 0)
            throw new BadRequestException(response.AddressRejected
                ? "Nhà vận chuyển từ chối địa chỉ kho (kiểm tra địa chỉ / số điện thoại kho)."
                : "Không có nhà vận chuyển nào phục vụ tuyến giữa hai kho (bật provider cho kho đi).");
        if (response.Shipments.Count > 0 && response.Shipments.Count != parcels.Count)
            throw new BadRequestException("Số external shipment provider trả về không khớp số kiện.");

        var now = Now;
        if (shipment == null)
            db.Add(shipment = new StockTransferShipment { StockTransferId = transferId });
        db.RemoveRange(shipment.Parcels);
        shipment.Parcels = parcels;
        var quote = new TransferQuote
        {
            ExternalProviderCode = response.ExternalProviderCode,
            ExternalShipmentIds = response.Shipments.Select(x => x.ShipmentId).ToList(),
            Rates = response.Rates.Select(x => new TransferRateDto
            {
                RateId = x.RateId, ProviderCode = x.ProviderCode, Carrier = x.Carrier, Service = x.Service, Rate = x.Rate, Currency = x.Currency, DeliveryDays = x.DeliveryDays
            }).ToList()
        };
        (shipment.Status, shipment.QuoteJson, shipment.QuotedAt, shipment.LastError, shipment.UpdatedAt) =
            (TransferLabelStatus.Quoted, JsonSerializer.Serialize(quote), now, null, now);
        await SaveAsync(ct);
        return await BuildAsync(transferId, ct);
    }

    // Mua label (cùng kỹ thuật packing): 1. giành quyền 2. lưu ý định 3. gọi provider 4. lưu kết quả
    public async Task<TransferShippingDto> BuyLabelAsync(int transferId, TransferBuyLabelDto dto, CancellationToken ct = default)
    {
        var transfer = await LoadTransferAsync(transferId, ct);
        await operators.EnsureCanOperateAsync(transfer.FromWarehouseId, ct);
        if (transfer.Status != StockTransferStatus.Approved)
            throw new ConflictException("Chỉ mua label cho phiếu đã duyệt, chưa xuất.");
        var shipment = await db.Set<StockTransferShipment>().AsNoTracking().Include(x => x.Parcels).SingleOrDefaultAsync(x => x.StockTransferId == transferId, ct)
            ?? throw new BadRequestException("Lấy giá vận chuyển trước khi mua label.");
        var now = Now;
        TransferShippingRules.EnsureQuoteFresh(shipment, now);
        var quote = JsonSerializer.Deserialize<TransferQuote>(shipment.QuoteJson!)!;
        var rate = quote.Rates.SingleOrDefault(x => x.RateId == dto.RateId)
            ?? throw new BadRequestException("Rate không thuộc báo giá hiện tại, vui lòng lấy giá lại.");
        var providerCode = rate.ProviderCode ?? throw new BadRequestException("Rate không có nhà vận chuyển.");
        var route = await availability.GetProviderForWarehouseAsync(transfer.FromWarehouseId, providerCode);
        var parcels = shipment.Parcels.OrderBy(x => x.Id).ToList();
        var attempt = timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        // EasyPost: external shipment tạo lúc báo giá (đúng provider đó); GHN: mã tham chiếu do ta sinh (client_order_code)
        var usesQuoteShipments = route.Provider.RequiresPreCreatedShipments && quote.ExternalProviderCode == providerCode && quote.ExternalShipmentIds.Count == parcels.Count;
        if (route.Provider.RequiresPreCreatedShipments && !usesQuoteShipments)
            throw new BadRequestException("Báo giá không có shipment của nhà vận chuyển này, vui lòng lấy giá lại.");
        var references = parcels.Select((p, i) => usesQuoteShipments ? quote.ExternalShipmentIds[i] : TransferShippingRules.ParcelReference(transferId, p.Id, attempt)).ToList();

        // 1. CLAIM ⚙️ UPDATE có điều kiện: 2 request song song → chỉ 1 gọi provider
        var claimed = await db.Set<StockTransferShipment>()
            .Where(x => x.StockTransferId == transferId && (x.Status == TransferLabelStatus.Quoted || x.Status == TransferLabelStatus.Failed || x.Status == TransferLabelStatus.Voided))
            .ExecuteUpdateAsync(x => x.SetProperty(s => s.Status, TransferLabelStatus.PurchaseInProgress).SetProperty(s => s.ClaimedAt, now)
                .SetProperty(s => s.Attempt, attempt).SetProperty(s => s.ProviderCode, providerCode).SetProperty(s => s.RateId, rate.RateId)
                .SetProperty(s => s.Carrier, rate.Carrier).SetProperty(s => s.Service, rate.Service).SetProperty(s => s.Rate, rate.Rate)
                .SetProperty(s => s.Currency, rate.Currency).SetProperty(s => s.UpdatedAt, now), ct);
        if (claimed == 0)
            throw new ConflictException("Label đang được mua hoặc đã mua cho phiếu này.");

        // 2. INTENT: mã tham chiếu từng kiện lưu TRƯỚC khi gọi provider (đối soát được khi kết quả mơ hồ)
        for (var i = 0; i < parcels.Count; i++)
            await db.Set<StockTransferParcel>().Where(x => x.Id == parcels[i].Id)
                .ExecuteUpdateAsync(x => x.SetProperty(p => p.ExternalShipmentId, references[i]).SetProperty(p => p.ExternalRateId, rate.RateId), ct);

        var request = await BuyRequestAsync(transfer, parcels, references, rate, route.ShopId, ct);

        // 3. BUY
        LabelBoughtResult result;
        try
        {
            result = await labels.BuyLabelAsync(request, providerCode, ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is { } code && (int)code is >= 400 and < 500)
        {
            await ReleaseAsync(transferId, TransferLabelStatus.Failed, $"Nhà vận chuyển từ chối ({(int)code}).");
            logger.LogWarning(ex, "Provider từ chối mua label cho phiếu điều chuyển {TransferId} ({StatusCode}).", transferId, (int)code);
            throw new BadRequestException($"Nhà vận chuyển từ chối mua label ({(int)code}). Vui lòng lấy giá lại.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Không xác định được kết quả mua label cho phiếu điều chuyển {TransferId}; giữ PurchaseInProgress, cần đối soát.", transferId);
            throw new ConflictException("Không xác định được kết quả mua label. Phiếu đang chờ đối soát, không mua lại trước khi đối soát.");
        }

        // 4. SAVE
        try
        {
            await ApplyPurchasedAsync(transferId, result, "Mua label", ct);
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "Đã mua label cho phiếu điều chuyển {TransferId} nhưng lưu kết quả thất bại; giữ PurchaseInProgress, cần đối soát.", transferId);
            throw new ConflictException("Đã mua label nhưng lưu kết quả thất bại. Đối soát để ghi nhận label.");
        }
        return await BuildAsync(transferId, ct);
    }

    // Đối soát PurchaseInProgress (chỉ đọc ở provider): đủ label → ghi nhận; không kiện nào → trả quyền (Failed); một phần → giữ
    public async Task<TransferShippingDto> ReconcileAsync(int transferId, CancellationToken ct = default)
    {
        var transfer = await LoadTransferAsync(transferId, ct);
        if (!currentUser.IsInRole("Admin"))
            await operators.EnsureCanOperateAsync(transfer.FromWarehouseId, ct);
        var shipment = await db.Set<StockTransferShipment>().AsNoTracking().Include(x => x.Parcels).SingleOrDefaultAsync(x => x.StockTransferId == transferId, ct)
            ?? throw new NotFoundException("Phiếu chưa có vận đơn.");
        if (shipment.Status != TransferLabelStatus.PurchaseInProgress)
            return await BuildAsync(transferId, ct);
        if (shipment.ClaimedAt is { } claimedAt && Now - claimedAt < TransferShippingRules.ReconcileDelay)
            throw new ConflictException("Lần mua label vừa bắt đầu, đợi vài phút rồi đối soát.");
        var parcels = shipment.Parcels.OrderBy(x => x.Id).ToList();
        if (parcels.Any(x => x.ExternalShipmentId == null))
        {
            await ReleaseAsync(transferId, TransferLabelStatus.Failed, "Chưa gọi nhà vận chuyển (không có ý định đã lưu).");
            return await BuildAsync(transferId, ct);
        }
        var route = await availability.GetProviderForWarehouseAsync(transfer.FromWarehouseId, shipment.ProviderCode!);
        var rate = new TransferRateDto { RateId = shipment.RateId!, ProviderCode = shipment.ProviderCode, Carrier = shipment.Carrier ?? "", Service = shipment.Service ?? "" };
        var request = await BuyRequestAsync(transfer, parcels, parcels.Select(x => x.ExternalShipmentId!).ToList(), rate, route.ShopId, ct);
        var found = await labels.LookupPurchasedLabelsAsync(request, shipment.ProviderCode!, ct);
        if (found.ExternalShipments.Count == parcels.Count)
            await ApplyPurchasedAsync(transferId, found, "Đối soát: đã có label", ct);
        else if (found.ExternalShipments.Count == 0)
            await ReleaseAsync(transferId, TransferLabelStatus.Failed, "Đối soát: nhà vận chuyển chưa có label, mua lại được.");
        else
            await db.Set<StockTransferShipment>().Where(x => x.StockTransferId == transferId)
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.LastError, $"Đối soát: chỉ {found.ExternalShipments.Count}/{parcels.Count} kiện có label, cần xử lý tay."), ct);
        return await BuildAsync(transferId, ct);
    }

    // Hủy label trước khi hãng lấy hàng (phiếu chưa xuất) → báo giá / mua lại hoặc đi nội bộ
    public async Task<TransferShippingDto> VoidLabelAsync(int transferId, CancellationToken ct = default)
    {
        var transfer = await LoadTransferAsync(transferId, ct);
        await operators.EnsureCanOperateAsync(transfer.FromWarehouseId, ct);
        if (transfer.Status != StockTransferStatus.Approved)
            throw new ConflictException("Hàng đã xuất / hãng đã lấy: không hủy label được.");
        var shipment = await db.Set<StockTransferShipment>().Include(x => x.Parcels).SingleOrDefaultAsync(x => x.StockTransferId == transferId, ct)
            ?? throw new NotFoundException("Phiếu chưa có vận đơn.");
        if (shipment.Status != TransferLabelStatus.Purchased)
            throw new ConflictException("Phiếu chưa có label đã mua.");
        var parcels = shipment.Parcels.Where(x => x.TrackingCode != null).OrderBy(x => x.Id).ToList();
        var request = new ShippingPurchaseVoidRequest
        {
            Carrier = shipment.Carrier ?? "",
            ProviderShopId = (await availability.GetProviderForWarehouseAsync(transfer.FromWarehouseId, shipment.ProviderCode!)).ShopId,
            Parcels = parcels.Select(x => new ParcelShipmentVoidRequest
            {
                ParcelId = x.Id, TrackingCode = x.TrackingCode, ExternalShipmentId = x.ExternalShipmentId!, ExternalRateId = x.ExternalRateId ?? ""
            }).ToList()
        };
        var provider = providers.Get(shipment.ProviderCode!);
        var result = request.Parcels.Count == 1
            ? await provider.VoidSingleShippingPurchaseAsync(request, ct)
            : await provider.VoidMultiShippingPurchaseAsync(request, ct);
        if (result.ExternalRefunds.Count != request.Parcels.Count || !result.ExternalRefunds.All(x => x.Success))
            throw new BadRequestException("Hãng vận chuyển từ chối hủy một hoặc nhiều label.");
        var now = Now;
        foreach (var parcel in shipment.Parcels)
            (parcel.Status, parcel.TrackingCode, parcel.TrackingUrl, parcel.LabelUrl, parcel.ExternalShipmentId, parcel.ExternalRateId, parcel.StatusAt) =
                (TransferParcelStatus.Voided, null, null, null, null, null, now);
        (shipment.Status, shipment.VoidedAt, shipment.QuoteJson, shipment.QuotedAt, shipment.UpdatedAt) = (TransferLabelStatus.Voided, now, null, null, now);
        AddEvent(transferId, StockTransferAction.LabelVoided, $"Hủy label {shipment.Carrier} {shipment.Service}", now);
        await SaveAsync(ct);
        return await BuildAsync(transferId, ct);
    }

    // ---------- helpers ----------
    private async Task ApplyPurchasedAsync(int transferId, LabelBoughtResult result, string note, CancellationToken ct)
    {
        var shipment = await db.Set<StockTransferShipment>().Include(x => x.Parcels).SingleAsync(x => x.StockTransferId == transferId, ct);
        var now = Now;
        foreach (var parcel in shipment.Parcels)
        {
            var bought = result.ExternalShipments.FirstOrDefault(x => x.ParcelId == parcel.Id)
                ?? throw new InvalidOperationException($"Provider không trả label cho kiện {parcel.Id}.");
            (parcel.Status, parcel.TrackingCode, parcel.TrackingUrl, parcel.LabelUrl, parcel.StatusAt) =
                (TransferParcelStatus.LabelPurchased, bought.TrackingCode, bought.TrackingUrl, bought.LabelUrl, now);
            if (!string.IsNullOrEmpty(bought.ExternalShipmentId))
                parcel.ExternalShipmentId = bought.ExternalShipmentId;
        }
        var total = result.ExternalShipments.Sum(x => x.Rate);
        if (total > 0)
            (shipment.Rate, shipment.Currency) = (total, result.ExternalShipments[0].Currency ?? shipment.Currency);
        (shipment.Status, shipment.PurchasedAt, shipment.LastError, shipment.UpdatedAt) = (TransferLabelStatus.Purchased, now, null, now);
        AddEvent(transferId, StockTransferAction.LabelPurchased, $"{note}: {shipment.Carrier} {shipment.Service}, {string.Join(", ", shipment.Parcels.Select(x => x.TrackingCode))}", now);
        await db.SaveChangesAsync(ct);
    }

    private Task<int> ReleaseAsync(int transferId, TransferLabelStatus status, string error) =>
        db.Set<StockTransferShipment>().Where(x => x.StockTransferId == transferId && x.Status == TransferLabelStatus.PurchaseInProgress)
            .ExecuteUpdateAsync(x => x.SetProperty(s => s.Status, status).SetProperty(s => s.LastError, error).SetProperty(s => s.UpdatedAt, Now));

    private void AddEvent(int transferId, StockTransferAction action, string? note, DateTime now) =>
        db.Add(new StockTransferEvent { StockTransferId = transferId, Action = action, UserId = currentUser.UserId, At = now, Note = note?.Length > 500 ? note[..500] : note });

    private async Task<BuyLabelRequest> BuyRequestAsync(StockTransfer transfer, List<StockTransferParcel> parcels, List<string> references,
        TransferRateDto rate, string? shopId, CancellationToken ct)
    {
        var (from, to) = await AddressesAsync(transfer, ct);
        var variantIds = parcels.SelectMany(Items).Select(x => x.VariantId).Distinct().ToList();
        var variants = await db.Set<ProductVariants>().AsNoTracking().Where(x => variantIds.Contains(x.Id))
            .Select(x => new { x.Id, x.SKU, Name = x.Product.ProductName }).ToDictionaryAsync(x => x.Id, ct);
        var costs = await AverageCostsAsync(variantIds, ct);
        return new BuyLabelRequest
        {
            ExternalOrderId = StockTransferRules.Code(transfer.Id),
            ProviderShopId = shopId,
            Details = new LabelShipmentDetails
            {
                FromAddress = from, ToAddress = to, CodAmount = 0m,
                Parcels = parcels.Select(p => new LabelParcelDetails
                {
                    ParcelId = p.Id, Weight = p.Weight, Length = p.Length, Width = p.Width, Height = p.Height, DeclaredValue = p.DeclaredValue,
                    Items = Items(p).Select(i => new LabelItemDetails
                    {
                        Name = variants.GetValueOrDefault(i.VariantId)?.Name ?? $"Variant {i.VariantId}", Code = variants.GetValueOrDefault(i.VariantId)?.SKU,
                        Quantity = i.Quantity, UnitPrice = costs.GetValueOrDefault(i.VariantId)
                    }).ToList()
                }).ToList()
            },
            Parcels = parcels.Select((p, i) => new ParcelBuyLabelRequest
            {
                ParcelId = p.Id, ExternalShipmentId = references[i], ExternalRateId = rate.RateId,
                RequestBody = new LabelBuyRequestBody { Carrier = rate.Carrier, Service = rate.Service }
            }).ToList()
        };
    }

    private async Task<(Address From, Address To)> AddressesAsync(StockTransfer transfer, CancellationToken ct)
    {
        var warehouses = await db.Set<Warehouse>().AsNoTracking().Include(x => x.Country).Include(x => x.Province).Include(x => x.Ward)
            .Where(x => x.Id == transfer.FromWarehouseId || x.Id == transfer.ToWarehouseId).ToDictionaryAsync(x => x.Id, ct);
        return (AfterSaleShipmentRouteResolver.WarehouseAddress(warehouses[transfer.FromWarehouseId]),
            AfterSaleShipmentRouteResolver.WarehouseAddress(warehouses[transfer.ToWarehouseId]));
    }

    private async Task<Dictionary<int, decimal>> AverageCostsAsync(List<int> variantIds, CancellationToken ct) =>
        await db.Set<VariantCost>().AsNoTracking().Where(x => variantIds.Contains(x.ProductVariantId))
            .ToDictionaryAsync(x => x.ProductVariantId, x => x.AverageCost, ct);

    private static List<TransferParcelItem> Items(StockTransferParcel parcel) =>
        JsonSerializer.Deserialize<List<TransferParcelItem>>(parcel.ItemsJson) ?? [];

    // Kiện nhập tay: hàng của phiếu chia lần lượt vào kiện đầu (khai báo cho hãng theo phiếu, không cần chia chính xác)
    private static List<StockTransferParcel> ManualParcels(List<TransferParcelInputDto> input, List<StockTransferLine> lines)
    {
        TransferShippingRules.EnsureParcels(input);
        var items = lines.Select(x => new TransferParcelItem(x.ProductVariantId, x.Quantity)).ToList();
        return input.Select((x, i) => new StockTransferParcel
        {
            Weight = x.Weight, Length = x.Length, Width = x.Width, Height = x.Height,
            ItemsJson = JsonSerializer.Serialize(i == 0 ? items : []), Status = TransferParcelStatus.Pending
        }).ToList();
    }

    private async Task<List<StockTransferParcel>> EstimateParcelsAsync(List<StockTransferLine> lines, CancellationToken ct)
    {
        var variantIds = lines.Select(x => x.ProductVariantId).ToList();
        var productIds = await db.Set<ProductVariants>().AsNoTracking().Where(x => variantIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.ProductID, ct);
        var estimated = await estimator.EstimateAsync(lines.Select(x => new OrderItemAvailable
        {
            ProductId = productIds[x.ProductVariantId], productVariantId = x.ProductVariantId, Quantity = x.Quantity
        }).ToList());
        if (estimated.Count == 0 || estimated.Any(x => x.EstimateStatus == ParcelEstimateStatus.MissingPackagingSpec
                || x.ParcelWeight <= 0 || x.ParcelLength <= 0 || x.ParcelWidth <= 0 || x.ParcelHeight <= 0))
            throw new BadRequestException("Sản phẩm chưa có packaging spec, không ước tính được kiện: nhập kích thước kiện.");
        return estimated.Select(x => new StockTransferParcel
        {
            Weight = x.ParcelWeight, Length = x.ParcelLength, Width = x.ParcelWidth, Height = x.ParcelHeight, Status = TransferParcelStatus.Pending,
            ItemsJson = JsonSerializer.Serialize((x.EstimatedItems ?? []).Select(i => new TransferParcelItem(i.ProductVariantId, i.Quantity)).ToList())
        }).ToList();
    }

    private async Task<StockTransfer> LoadTransferAsync(int transferId, CancellationToken ct) =>
        await db.Set<StockTransfer>().AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == transferId, ct)
        ?? throw new NotFoundException("Không tìm thấy phiếu điều chuyển.");

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            throw new ConflictException("Vận đơn vừa thay đổi, vui lòng tải lại.");
        }
    }

    private async Task<TransferShippingDto> BuildAsync(int transferId, CancellationToken ct)
    {
        var transfer = await db.Set<StockTransfer>().AsNoTracking().SingleAsync(x => x.Id == transferId, ct);
        var shipment = await db.Set<StockTransferShipment>().AsNoTracking().Include(x => x.Parcels).SingleOrDefaultAsync(x => x.StockTransferId == transferId, ct);
        var quote = shipment?.QuoteJson != null && shipment.Status is TransferLabelStatus.Quoted or TransferLabelStatus.Failed
            ? JsonSerializer.Deserialize<TransferQuote>(shipment.QuoteJson) : null;
        return new TransferShippingDto
        {
            TransferId = transferId, Mode = transfer.ShippingMode, LabelStatus = shipment?.Status ?? TransferLabelStatus.NotQuoted,
            ProviderCode = shipment?.ProviderCode, Carrier = shipment?.Carrier, Service = shipment?.Service, Rate = shipment?.Rate, Currency = shipment?.Currency,
            QuotedAt = shipment?.QuotedAt, PurchasedAt = shipment?.PurchasedAt, PickedUpAt = shipment?.PickedUpAt, DeliveredAt = shipment?.DeliveredAt,
            LastError = shipment?.LastError, Rates = quote?.Rates ?? [],
            Parcels = (shipment?.Parcels ?? []).OrderBy(x => x.Id).Select(x => new TransferParcelDto
            {
                ParcelId = x.Id, Weight = x.Weight, Length = x.Length, Width = x.Width, Height = x.Height, DeclaredValue = x.DeclaredValue,
                Status = x.Status, TrackingCode = x.TrackingCode, TrackingUrl = x.TrackingUrl, LabelUrl = x.LabelUrl
            }).ToList()
        };
    }
}

// Tracking của hãng cho kiện điều chuyển (webhook / đối soát qua ShipmentTrackingService): chỉ đi tới; lần đầu hãng lấy hàng
// mà kho đi chưa bấm xuất → tự ghi xuất; giao tới → báo kho đến kiểm + nhận (số thực nhận vẫn do kho đến xác nhận)
public sealed class TransferCarrierTrackingTarget(StoreDbContext db, IStockTransferService transfers, IDomainEventOutbox outbox) : ICarrierTrackingTarget
{
    public async Task<bool> TryApplyAsync(CarrierTrackingUpdate update, CancellationToken cancellationToken = default)
    {
        var parcel = await db.Set<StockTransferParcel>().SingleOrDefaultAsync(x => x.TrackingCode == update.TrackingCode, cancellationToken);
        if (parcel == null)
            return false;
        if (TransferShippingRules.MapCarrierStatus(update.Status) is not { } next || !TransferShippingRules.CanMove(parcel.Status, next))
            return true;   // của mình, nhưng sự kiện cũ / không đổi trạng thái
        var shipment = await db.Set<StockTransferShipment>().Include(x => x.Parcels).SingleAsync(x => x.StockTransferId == parcel.StockTransferId, cancellationToken);
        var tracked = shipment.Parcels.Single(x => x.Id == parcel.Id);
        var at = update.EffectiveAt(DateTime.UtcNow);
        (tracked.Status, tracked.StatusAt) = (next, at);
        StockTransferAction? action = null;
        // Lỡ các sự kiện lấy hàng (app tắt; webhook đọc lại GHN thấy luôn "delivered") → giao tới cũng là đã lấy hàng
        if (next is TransferParcelStatus.InTransit or TransferParcelStatus.Delivered && shipment.PickedUpAt == null)
            (shipment.PickedUpAt, action) = (at, StockTransferAction.CarrierPickedUp);
        if (next == TransferParcelStatus.Delivered && shipment.Parcels.All(x => x.Status == TransferParcelStatus.Delivered))
            (shipment.DeliveredAt, action) = (at, StockTransferAction.CarrierDelivered);
        if (next == TransferParcelStatus.Problem)
            action = StockTransferAction.CarrierProblem;
        shipment.UpdatedAt = at;
        if (action is { } a)
        {
            db.Add(new StockTransferEvent { StockTransferId = parcel.StockTransferId, Action = a, UserId = 0, At = at, Note = $"{update.TrackingCode}: {update.Status} {update.Description}".Trim() });
            outbox.Add(new StockTransferChanged(parcel.StockTransferId, a));
        }
        await db.SaveChangesAsync(cancellationToken);
        // Hãng đã lấy / giao mà kho đi chưa bấm xuất → ghi xuất (trừ tồn kho đi) theo giờ hãng
        if (next is TransferParcelStatus.InTransit or TransferParcelStatus.Delivered)
            await transfers.MarkShippedByCarrierAsync(parcel.StockTransferId, shipment.PickedUpAt ?? at, cancellationToken);
        return true;
    }
}
