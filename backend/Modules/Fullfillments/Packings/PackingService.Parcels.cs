using Ecommerce.Application.Interfaces.Services;

namespace Ecommerce.Application.Services;

// CRUD/split/merge parcel và spec thực tế của parcel.
// Số lượng đóng gói được đối chiếu theo OrderWarehouseItem (một variant có thể
// có nhiều dòng: hàng mua + quà tặng), không vượt quá số lượng đã phân bổ.
public partial class PackingService
{
    public async Task<List<ParcelDto>> GetParcelsAsync(
        int shipmentId,
        CancellationToken cancellationToken)
    {
        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken,
                WarehouseAccess.View);

        return MapParcels(shipment);
    }

    public async Task<ParcelDto> GetParcelAsync(
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken,
                WarehouseAccess.View);

        return MapParcel(shipment, GetParcelOrThrow(shipment, parcelId));
    }

    public async Task<List<ParcelItemDto>> GetParcelItemsAsync(
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken,
                WarehouseAccess.View);

        return GetParcelOrThrow(shipment, parcelId).ParcelItems
            .Select(MapParcelItemToDto)
            .ToList();
    }

    // Tạo parcel mới từ phần hàng chưa đóng gói của order warehouse
    public async Task<ParcelDto> CreateParcelAsync(
        int shipmentId,
        CreateParcelRequest request,
        CancellationToken cancellationToken)
    {
        if (request?.CreateParcelItems == null ||
            request.CreateParcelItems.Count == 0)
        {
            throw new BadRequestException(
                "Parcel phải có ít nhất một item.");
        }

        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsurePackingEditable(shipment);

        var orderWarehouse =
            await LoadOrderWarehouseOfShipmentAsync(
                shipment,
                cancellationToken);

        var packedQuantities =
            GetPackedQuantities(orderWarehouse, null);

        var allocations = new List<(OrderWarehouseItem Item, int Quantity)>();

        foreach (var group in request.CreateParcelItems
                     .GroupBy(x => new { x.ProductVariantId, x.OrderItemId }))
        {
            var quantity = group.Sum(x => x.Quantity);

            ValidateRequestedQuantity(group.Key.ProductVariantId, quantity);

            allocations.AddRange(
                AllocateFromOrderWarehouse(
                    orderWarehouse,
                    packedQuantities,
                    group.Key.ProductVariantId,
                    group.Key.OrderItemId > 0 ? group.Key.OrderItemId : null,
                    quantity));
        }

        var parcel = CreateEmptyParcel();

        foreach (var (item, quantity) in allocations)
        {
            parcel.ParcelItems.Add(CreateParcelItem(item, quantity));
        }

        shipment.Parcels.Add(parcel);

        await RecalculateParcelSpecAsync(
            parcel,
            await _parcelSystemConfigRepository.GetCurrentAsync());

        await SaveShipmentChangesAsync(
            shipment,
            orderWarehouse,
            cancellationToken);

        return MapParcel(shipment, parcel);
    }

    // Thay toàn bộ nội dung parcel bằng danh sách item mới
    public async Task<ParcelDto> UpdateParcelAsync(
        int shipmentId,
        int parcelId,
        UpdateParcelRequest request,
        CancellationToken cancellationToken)
    {
        if (request?.UpdateParcelItem == null ||
            request.UpdateParcelItem.Count == 0)
        {
            throw new BadRequestException(
                "Parcel phải có ít nhất một item, hãy xóa parcel nếu không còn hàng.");
        }

        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsurePackingEditable(shipment);

        var parcel = GetParcelOrThrow(shipment, parcelId);

        var orderWarehouse =
            await LoadOrderWarehouseOfShipmentAsync(
                shipment,
                cancellationToken);

        // Số lượng đã đóng gói ở các parcel KHÁC
        var packedQuantities =
            GetPackedQuantities(orderWarehouse, parcel.Id);

        var requested = GroupRequestedQuantities(
            request.UpdateParcelItem
                .Select(x => (x.ProductVariantId, x.Quantity)));

        var allocations = new List<(OrderWarehouseItem Item, int Quantity)>();

        foreach (var (productVariantId, quantity) in requested)
        {
            allocations.AddRange(
                AllocateFromOrderWarehouse(
                    orderWarehouse,
                    packedQuantities,
                    productVariantId,
                    null,
                    quantity));
        }

        foreach (var item in parcel.ParcelItems.ToList())
        {
            parcel.ParcelItems.Remove(item);
            _packingRepository.RemoveParcelItem(item);
        }

        foreach (var (item, quantity) in allocations)
        {
            parcel.ParcelItems.Add(CreateParcelItem(item, quantity));
        }

        // Nội dung đổi -> tính lại spec, mapping provider cũ không còn đúng
        await RemoveProviderMappingsAsync(shipment.Id, [parcel.Id]);

        await RecalculateParcelSpecAsync(
            parcel,
            await _parcelSystemConfigRepository.GetCurrentAsync());

        await SaveShipmentChangesAsync(
            shipment,
            orderWarehouse,
            cancellationToken);

        return MapParcel(shipment, parcel);
    }

    public async Task<bool> DeleteParcelAsync(
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsurePackingEditable(shipment);

        var parcel = GetParcelOrThrow(shipment, parcelId);

        var orderWarehouse =
            await LoadOrderWarehouseOfShipmentAsync(
                shipment,
                cancellationToken);

        await RemoveParcelAsync(shipment, parcel);

        await SaveShipmentChangesAsync(
            shipment,
            orderWarehouse,
            cancellationToken);

        return true;
    }

    // =========================================================
    // PARCEL SPLIT / MERGE
    // =========================================================

    // Tách một phần hàng của parcel sang parcel mới trong cùng shipment
    public async Task<List<ParcelDto>> SplitParcelAsync(
        int shipmentId,
        int parcelId,
        SplitParcelRequest request,
        CancellationToken cancellationToken)
    {
        if (request?.ParcelItems == null || request.ParcelItems.Count == 0)
        {
            throw new BadRequestException(
                "Danh sách sản phẩm cần split không được rỗng.");
        }

        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsurePackingEditable(shipment);

        var parcel = GetParcelOrThrow(shipment, parcelId);

        var orderWarehouse =
            await LoadOrderWarehouseOfShipmentAsync(
                shipment,
                cancellationToken);

        var requested = GroupRequestedQuantities(
            request.ParcelItems
                .Select(x => (x.ProductVariantId, x.Quantity)));

        var moves = TakeFromParcel(parcel, requested);

        if (moves.Sum(x => x.Quantity) >=
            parcel.ParcelItems.Sum(x => x.Quantity))
        {
            throw new BadRequestException(
                "Không thể tách toàn bộ hàng của parcel.");
        }

        var newParcel = CreateEmptyParcel();
        shipment.Parcels.Add(newParcel);

        MoveItems(moves, newParcel);
        RemoveEmptyItems(parcel);

        await RemoveProviderMappingsAsync(shipment.Id, [parcel.Id]);

        var config = await _parcelSystemConfigRepository.GetCurrentAsync();

        await RecalculateParcelSpecAsync(parcel, config);
        await RecalculateParcelSpecAsync(newParcel, config);

        await SaveShipmentChangesAsync(
            shipment,
            orderWarehouse,
            cancellationToken);

        return MapParcels(shipment);
    }

    // Gộp các parcel vào parcel có Id nhỏ nhất, các parcel còn lại bị xóa
    public async Task<List<ParcelDto>> MergeParcelsAsync(
        int shipmentId,
        MergeParcelRequest request,
        CancellationToken cancellationToken)
    {
        var parcelIds = request?.ParcelIds?
            .Distinct()
            .ToList() ?? [];

        if (parcelIds.Count < 2)
        {
            throw new BadRequestException(
                "Cần chọn ít nhất 2 parcel khác nhau để gộp.");
        }

        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsurePackingEditable(shipment);

        var selectedParcels = shipment.Parcels
            .Where(x => parcelIds.Contains(x.Id))
            .OrderBy(x => x.Id)
            .ToList();

        if (selectedParcels.Count != parcelIds.Count)
        {
            throw new BadRequestException(
                "Có parcel không thuộc shipment này.");
        }

        if (selectedParcels.Select(x => x.IsOverSized).Distinct().Count() > 1)
        {
            throw new BadRequestException(
                "Không thể gộp parcel thường với parcel quá khổ.");
        }

        var orderWarehouse =
            await LoadOrderWarehouseOfShipmentAsync(
                shipment,
                cancellationToken);

        var target = selectedParcels[0];

        foreach (var source in selectedParcels.Skip(1))
        {
            MoveItems(
                source.ParcelItems
                    .Select(x => (x, x.Quantity))
                    .ToList(),
                target);

            await RemoveParcelAsync(shipment, source);
        }

        await RemoveProviderMappingsAsync(shipment.Id, [target.Id]);

        await RecalculateParcelSpecAsync(
            target,
            await _parcelSystemConfigRepository.GetCurrentAsync());

        await SaveShipmentChangesAsync(
            shipment,
            orderWarehouse,
            cancellationToken);

        return MapParcels(shipment);
    }

    // =========================================================
    // PARCEL SPEC
    // =========================================================

    // Kho nhập spec thực tế sau khi cân/đo parcel
    public async Task<ParcelDto> UpdateParcelSpecAsync(
        int shipmentId,
        int parcelId,
        UpdateParcelSpecRequest request,
        CancellationToken cancellationToken)
    {
        if (request == null ||
            request.ActualWidth <= 0 ||
            request.ActualHeight <= 0 ||
            request.ActualLength <= 0 ||
            request.ActualWeight <= 0)
        {
            throw new BadRequestException(
                "Kích thước và trọng lượng phải lớn hơn 0.");
        }

        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsurePackingEditable(shipment);

        var parcel = GetParcelOrThrow(shipment, parcelId);

        parcel.ParcelWidth = request.ActualWidth;
        parcel.ParcelHeight = request.ActualHeight;
        parcel.ParcelLength = request.ActualLength;
        parcel.ParcelWeight = request.ActualWeight;

        parcel.IsManuallyAdjusted = true;
        shipment.IsManuallyAdjusted = true;

        parcel.IsOverSized = IsParcelOverSized(
            parcel,
            await _parcelSystemConfigRepository.GetCurrentAsync());

        parcel.ParcelEstimationStatus =
            parcel.IsOverSized
                ? ParcelEstimateStatus.Oversized
                : ParcelEstimateStatus.Normal;

        parcel.Message =
            parcel.IsOverSized
                ? "Parcel vượt quá kích thước/khối lượng tối đa."
                : null;

        shipment.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return MapParcel(shipment, parcel);
    }

    // Bỏ kích thước kho nhập tay, dùng lại quy cách mặc định (tính từ PackagingSpec như lúc đặt đơn / tạo kiện)
    public async Task<ParcelDto> ResetParcelSpecAsync(
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsurePackingEditable(shipment);

        var parcel = GetParcelOrThrow(shipment, parcelId);

        await RecalculateParcelSpecAsync(
            parcel,
            await _parcelSystemConfigRepository.GetCurrentAsync());

        shipment.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return MapParcel(shipment, parcel);
    }

    // =========================================================
    // HELPERS
    // =========================================================

    private static Parcel GetParcelOrThrow(
        OrderWarehouseShipment shipment,
        int parcelId)
    {
        ValidateId(parcelId);

        return shipment.Parcels.FirstOrDefault(x => x.Id == parcelId)
            ?? throw new NotFoundException(
                $"Không tìm thấy parcel {parcelId} trong shipment {shipment.Id}.");
    }

    // OrderWarehouse của shipment kèm mọi shipment/parcel (để tính số lượng đã đóng gói)
    private async Task<OrderWarehouse> LoadOrderWarehouseOfShipmentAsync(
        OrderWarehouseShipment shipment,
        CancellationToken cancellationToken)
    {
        return await _packingRepository.GetOrderWarehouseForPackingAsync(
                shipment.OrderWarehouseId,
                cancellationToken)
            ?? throw new NotFoundException(
                "Không tìm thấy thông tin order warehouse.");
    }

    // Sau mỗi thay đổi parcel: phí ship checkout của shipment, summary,
    // status (shipment -> warehouse -> order), rồi lưu
    private async Task SaveShipmentChangesAsync(
        OrderWarehouseShipment shipment,
        OrderWarehouse orderWarehouse,
        CancellationToken cancellationToken)
    {
        shipment.CheckoutShippingCost =
            CalculateCheckoutShippingCost(shipment);

        shipment.UpdatedAt = DateTime.UtcNow;

        RecalculateOrderWarehouseSummary(orderWarehouse);

        await RecalculateOrderStatusesAsync(
            orderWarehouse.OrderId,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    // Số lượng đã đóng gói theo OrderWarehouseItemId (bỏ qua 1 parcel nếu cần)
    private static Dictionary<int, int> GetPackedQuantities(
        OrderWarehouse orderWarehouse,
        int? excludeParcelId)
    {
        // Parcel after-sale trỏ về dòng hàng gốc để truy vết, không phải số lượng đóng gói của đơn
        return orderWarehouse.Shipments
            .Where(x => x.AftersaleId == null)
            .SelectMany(x => x.Parcels)
            .Where(x => excludeParcelId == null || x.Id != excludeParcelId)
            .SelectMany(x => x.ParcelItems)
            .GroupBy(x => x.OrderWarehouseItemId)
            .ToDictionary(x => x.Key, x => x.Sum(i => i.Quantity));
    }

    private static void ValidateRequestedQuantity(
        int productVariantId,
        int quantity)
    {
        ValidateId(productVariantId);

        if (quantity <= 0)
        {
            throw new BadRequestException(
                $"Quantity của ProductVariant {productVariantId} phải lớn hơn 0.");
        }
    }

    // Gom các dòng trùng ProductVariantId trong request
    private static List<(int ProductVariantId, int Quantity)> GroupRequestedQuantities(
        IEnumerable<(int ProductVariantId, int Quantity)>? items)
    {
        var result = (items ?? [])
            .GroupBy(x => x.ProductVariantId)
            .Select(g => (ProductVariantId: g.Key, Quantity: g.Sum(x => x.Quantity)))
            .ToList();

        if (result.Count == 0)
        {
            throw new BadRequestException(
                "Danh sách sản phẩm không được rỗng.");
        }

        foreach (var (productVariantId, quantity) in result)
        {
            ValidateRequestedQuantity(productVariantId, quantity);
        }

        return result;
    }

    // Phân bổ quantity vào các OrderWarehouseItem của variant còn chưa đóng gói;
    // cập nhật packedQuantities để các dòng sau trong cùng request thấy phần đã dùng
    private static List<(OrderWarehouseItem Item, int Quantity)> AllocateFromOrderWarehouse(
        OrderWarehouse orderWarehouse,
        Dictionary<int, int> packedQuantities,
        int productVariantId,
        int? orderItemId,
        int quantity)
    {
        var candidates = orderWarehouse.Items
            .Where(x =>
                x.ProductVariantId == productVariantId &&
                (orderItemId == null || x.OrderItemId == orderItemId))
            .OrderBy(x => x.Type)
            .ThenBy(x => x.Id)
            .ToList();

        if (candidates.Count == 0)
        {
            throw new BadRequestException(
                $"ProductVariant {productVariantId} không thuộc order warehouse này.");
        }

        var available = candidates.Sum(x =>
            x.Quantity - packedQuantities.GetValueOrDefault(x.Id));

        if (quantity > available)
        {
            throw new BadRequestException(
                $"ProductVariant {productVariantId} chỉ còn {Math.Max(available, 0)} chưa được đóng gói.");
        }

        var result = new List<(OrderWarehouseItem, int)>();
        var remaining = quantity;

        foreach (var candidate in candidates)
        {
            if (remaining == 0) break;

            var free =
                candidate.Quantity -
                packedQuantities.GetValueOrDefault(candidate.Id);

            if (free <= 0) continue;

            var take = Math.Min(free, remaining);

            result.Add((candidate, take));

            packedQuantities[candidate.Id] =
                packedQuantities.GetValueOrDefault(candidate.Id) + take;

            remaining -= take;
        }

        return result;
    }

    // Chọn các ParcelItem nguồn cho từng variant được yêu cầu (chưa sửa entity)
    private static List<(ParcelItem Item, int Quantity)> TakeFromParcel(
        Parcel parcel,
        List<(int ProductVariantId, int Quantity)> requested)
    {
        var result = new List<(ParcelItem, int)>();

        foreach (var (productVariantId, quantity) in requested)
        {
            var sources = parcel.ParcelItems
                .Where(x =>
                    x.ProductVariantId == productVariantId &&
                    x.Quantity > 0)
                .OrderBy(x => x.Id)
                .ToList();

            var available = sources.Sum(x => x.Quantity);

            if (sources.Count == 0)
            {
                throw new BadRequestException(
                    $"ProductVariant {productVariantId} không nằm trong parcel {parcel.Id}.");
            }

            if (quantity > available)
            {
                throw new BadRequestException(
                    $"ProductVariant {productVariantId} trong parcel {parcel.Id} chỉ có {available}, không thể chuyển {quantity}.");
            }

            var remaining = quantity;

            foreach (var source in sources)
            {
                if (remaining == 0) break;

                var take = Math.Min(source.Quantity, remaining);

                result.Add((source, take));

                remaining -= take;
            }
        }

        return result;
    }

    // Chuyển quantity từ các ParcelItem nguồn sang parcel đích (gộp theo OrderWarehouseItem)
    private static void MoveItems(
        List<(ParcelItem Item, int Quantity)> moves,
        Parcel target)
    {
        foreach (var (source, quantity) in moves)
        {
            source.Quantity -= quantity;

            var existing = target.ParcelItems.FirstOrDefault(x =>
                x != source &&
                x.OrderWarehouseItemId == source.OrderWarehouseItemId);

            if (existing != null)
            {
                existing.Quantity += quantity;
                continue;
            }

            target.ParcelItems.Add(new ParcelItem
            {
                OrderItemId = source.OrderItemId,
                ProductVariantId = source.ProductVariantId,
                ProductVariant = source.ProductVariant,
                OrderWarehouseItemId = source.OrderWarehouseItemId,
                OrderWarehouseItem = source.OrderWarehouseItem,
                Quantity = quantity
            });
        }
    }

    private void RemoveEmptyItems(Parcel parcel)
    {
        foreach (var item in parcel.ParcelItems
                     .Where(x => x.Quantity <= 0)
                     .ToList())
        {
            parcel.ParcelItems.Remove(item);
            _packingRepository.RemoveParcelItem(item);
        }
    }

    private static Parcel CreateEmptyParcel()
    {
        return new Parcel
        {
            Status = ParcelStatus.Packing,
            ParcelEstimationStatus = ParcelEstimateStatus.NotCalculated
        };
    }

    private static ParcelItem CreateParcelItem(
        OrderWarehouseItem item,
        int quantity)
    {
        return new ParcelItem
        {
            OrderItemId = item.OrderItemId,
            ProductVariantId = item.ProductVariantId,
            ProductVariant = item.OrderItem?.ProductVariants!,
            OrderWarehouseItemId = item.Id,
            OrderWarehouseItem = item,
            Quantity = quantity
        };
    }

    private static List<ParcelDto> MapParcels(OrderWarehouseShipment shipment)
    {
        return shipment.Parcels
            .OrderBy(x => x.Id)
            .Select((x, index) => MapParcelToDto(x, index + 1))
            .ToList();
    }

    private static ParcelDto MapParcel(
        OrderWarehouseShipment shipment,
        Parcel parcel)
    {
        var parcelNumber = shipment.Parcels
            .OrderBy(x => x.Id)
            .ToList()
            .IndexOf(parcel) + 1;

        return MapParcelToDto(parcel, parcelNumber);
    }
}
