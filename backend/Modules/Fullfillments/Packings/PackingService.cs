using AutoMapper;
using Ecommerce.Application.Interfaces.Repositories;
using Ecommerce.Application.Interfaces.Services;
using InteractHub.Api.Infrastructure.Redis;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Ecommerce.Application.Services;

public class PackingService : IPackingService
{
    private readonly IPackingRepository _packingRepository;

    public PackingService(
        IPackingRepository packingRepository)
    {
        _packingRepository = packingRepository;
    }


    // =========================================================
    // ORDER WAREHOUSE PACKING
    // =========================================================

    public async Task<PackingDetailDto> GetPackingDetailAsync(
     int orderWarehouseId,
     CancellationToken cancellationToken)
    {
        var orderWarehouse =
            await _packingRepository.GetOrderWarehouseAsync(
                orderWarehouseId,
                cancellationToken);

        if (orderWarehouse == null)
        {
            throw new NotFoundException(
                "Order warehouse was not found.");
        }

        // =====================================================
        // Allocated
        // =====================================================

        var allocatedItems = orderWarehouse.Items?
            .GroupBy(x => x.ProductVariantId)
            .Select(g => new OrderWarehouseItemDto
            {
                ProductVariantId = g.Key,

                OrderItemId = g.First().OrderItemId,

                Quantity = g.Sum(x => x.Quantity),

                Type = g.First().Type,

                ParentOrderWarehouseItemId =
                    g.First().ParentOrderWarehouseItemId
            })
            .ToList() ?? [];

        // =====================================================
        // Packed
        // =====================================================

        var packedItems = orderWarehouse.Shipments?
            .SelectMany(x => x.Parcels)
            .SelectMany(x => x.ParcelItems)
            .GroupBy(x => x.ProductVariantId)
            .Select(g => new PackingItemDto
            {
                ProductVariantId = g.Key,

                PackedQuantity =
                    g.Sum(x => x.Quantity)
            })
            .ToList() ?? [];

        var packedItemDict = packedItems
            .ToDictionary(
                x => x.ProductVariantId,
                x => x.PackedQuantity);

        // =====================================================
        // Remaining
        // =====================================================

        var remainingItems = allocatedItems
            .Select(x =>
            {
                var packedQuantity =
                    packedItemDict.GetValueOrDefault(
                        x.ProductVariantId,
                        0);

                return new OrderWarehouseItemDto
                {
                    ProductVariantId =
                        x.ProductVariantId,

                    OrderItemId =
                        x.OrderItemId,

                    Quantity =
                        x.Quantity - packedQuantity,

                    Type = x.Type,

                    ParentOrderWarehouseItemId =
                        x.ParentOrderWarehouseItemId
                };
            })
            .Where(x => x.Quantity > 0)
            .ToList();

        // =====================================================
        // Result
        // =====================================================

        return new PackingDetailDto
        {
            OrderWarehouseId =
                orderWarehouse.Id,

            OrderId =
                orderWarehouse.OrderId,

            WarehouseId =
                orderWarehouse.WarehouseId,

            WarehouseName =
                orderWarehouse.Warehouse?.Name,

            Status =
                orderWarehouse.Status,

            TotalQuantity =
                orderWarehouse.TotalQuantity,

            CheckoutShippingCost =
                orderWarehouse.CheckoutShippingCost,

            ActualShippingCost =
                orderWarehouse.ActualShippingCost,

            ShipmentCount =
                orderWarehouse.Shipments?.Count ?? 0,

            ParcelCount =
                orderWarehouse.Shipments?
                    .Sum(x => x.Parcels.Count) ?? 0,

            Note =
                orderWarehouse.Note,

            AllocatedItems =
                allocatedItems,

            PackedItems =
                packedItems,

            RemainingItems =
                remainingItems,

            Shipments =
                orderWarehouse.Shipments?
                    .Select(x => new ShipmentSummaryDto
                    {
                        Id = x.Id,

                        Status = x.Status,

                        ParcelCount =
                            x.Parcels.Count
                    })
                    .ToList() ?? []
        };
    }
    // =========================================================
    // SHIPMENT
    // =========================================================

    public async Task<List<ShipmentDto>> GetShipmentsAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken)
    {
        // TODO
        throw new NotImplementedException();
    }

    public async Task<ShipmentDto> GetShipmentAsync(
    int orderWarehouseShipmentId,
    CancellationToken cancellationToken)
    {
        var shipment = await _orderWarehouseShipmentRepository
            .GetByIdAsync(orderWarehouseShipmentId, cancellationToken);

        if (shipment == null)
            throw new NotFoundException(
                "Không tìm thấy thông tin shipment của order hiện tại.");


        return new ShipmentDto
        {
            ShipmentId = shipment.Id,

            ShipmentNumber = int.Parse(shipment.ShipmentNumber),

            CreatedAt = shipment.CreatedAt,

            Status = shipment.Status,

            CheckoutShippingMethod = shipment.CheckoutShippingMethodName ?? string.Empty,

            CheckoutShippingRate = shipment.CheckoutShippingCost,

            CheckoutCurrency = string.Empty,

            FulfillmentShippingMethod = shipment.FulfillmentShippingMethodName,

            FulfillmentShippingRate = shipment.ActualShippingCost,

            FulfillmentCurrency = null,

            IsShippingPreferenceOverridden = false,

            ShippingOverrideReason = null,

            ShippingProvider = shipment.Carrier,

            ProviderShipmentId = null,

            TrackingNumber = shipment.TrackingCode,

            LabelUrl = shipment.LabelUrl,

            LabelPurchasedAt = shipment.LabelPurchasedAt,

            ParcelCount = shipment.Parcels.Count,

            TotalItemQuantity = shipment.Parcels
                .SelectMany(p => p.Items)
                .Sum(x => x.Quantity),

            TotalWeight = shipment.Parcels
                .Sum(p => p.Weight),

            Parcels = shipment.Parcels
                .Select((p, Index) => new ParcelDto
                {
                    ParcelId = p.Id,
                    ParcelNumber = Index,
                    CalculatedSpec = shipment.Parcels.First(x => x.Id == p.Id).Select(x => new ParcelSpecDto
                    {
                        TotalWeight = x.ParcelWeight,
                        Height = x.ParcelHeight,
                        Width = x.ParcelWidth,
                        Length = x.ParcelLength
                    }),

                    FinalSpec = shipment.Parcels.First(x => x.Id == p.Id).Select(x => new ParcelSpecDto
                    {
                        TotalWeight = x.ParcelWeight,
                        Height = x.ParcelHeight,
                        Width = x.ParcelWidth,
                        Length = x.ParcelLength
                    }),

                    IsManuallyAdjusted = p.IsManuallyAdjusted,
                    IsOversized = p.ParcelEstimateStatus == ParcelEstimateStatus.Oversized ? true : false,
                    TotalItemQuantity = p.ParcelItems.Sum(x => x.Quantity),
                    Warnings = p.Warnings,
                    Items = p.ParcelItems.Select(x => new ParcelItemDto
                    {
                        ProductVariantId = x.ProductVariantId,
                        ProductId = x.ProductVariants.ProductId,
                        Sku = x.ProductVariants.Sku,
                        ProductName = x.ProductVariants.Product.ProductName,
                        ImageUrl = x.ProductVariants.ImageUrl,
                        ShortDescription = x.ProductVariants.Description,
                        OptionValues = x.ProductVariants.ProductVariantValues,
                        Quantity = x.Quantity,
                        IsRequiredSeparateParcel = x.ProductVariants.IsRequiredSeparateParcel,
                        ShippingPreference = x.ShippingPreference,
                        Gifts = x.Gifts.Select(x => new GiftSnapshotDto
                        {
                            ProductId = x.ProductId,
                            ProductVariantId = x.ProductVariantId,
                            ProductName = x.ProductName,
                            Sku = x.Sku,
                            Quantity = x.Quantity,
                            ImageUrl = x.ImageUrl
                        })
                    })
                })
                .ToList()
        };
    }

    public async Task<ShipmentDto> CreateShipmentAsync(
     int orderWarehouseId,
     CancellationToken cancellationToken)
    {
        var orderWarehouse = await _orderWarehouseRepository
            .GetByIdAsync(orderWarehouseId, cancellationToken);

        if (orderWarehouse == null)
            throw new NotFoundException(
                "Không tìm thấy thông tin order warehouse.");

        var ShipmentNumber = orderWarehouse.Shipments.Count;

        var shipment = new OrderWarehouseShipment
        {
            OrderWarehouseId = orderWarehouseId,

            ShipmentNumber = ShipmentNumber + 1,

            Status = ShipmentStatus.Processing,

            CheckoutShippingCost = 0,

            ActualShippingCost = 0,

            CheckoutShippingMethodName = null,
            FulfillmentShippingMethodName = null,

            Carrier = null,

            Service = null,

            TrackingCode = null,

            CreatedAt = DateTime.UtcNow,

            UpdatedAt = null
        };

        await _orderWarehouseShipmentRepository.AddAsync(
            shipment,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return _mapper.Map<ShipmentDto>(shipment);
    }

    //sau khi buy label, hàm buy label gọi hàm này để update vô shipment
    public async Task<ShipmentDto> UpdateShipmentAsync(
     int orderWarehouseShipmentId,
     UpdateShipmentRequest request,
     CancellationToken cancellationToken)
    {
        var shipment = await _orderWarehouseShipmentRepository
            .GetByIdAsync(
                orderWarehouseShipmentId,
                cancellationToken);

        if (shipment == null)
            throw new NotFoundException(
                "Không tìm thấy thông tin shipment.");

        shipment.FulfillmentShippingMethod =
            request.FulfillmentShippingMethod;

        shipment.FulfillmentShippingRate =
            request.FulfillmentShippingRate;

        shipment.FulfillmentCurrency =
            request.FulfillmentCurrency;

        shipment.IsShippingPreferenceOverridden =
            request.IsShippingPreferenceOverridden;

        shipment.ShippingOverrideReason =
            request.IsShippingPreferenceOverridden
                ? request.ShippingOverrideReason
                : null;

        shipment.ShippingProvider =
            request.ShippingProvider;

        shipment.ProviderShipmentId =
            request.ProviderShipmentId;

        shipment.TrackingNumber =
            request.TrackingNumber;

        shipment.LabelUrl =
            request.LabelUrl;

        shipment.LabelPurchasedAt =
            request.LabelPurchasedAt;

        shipment.UpdatedAt = DateTime.UtcNow;

        await _orderWarehouseShipmentRepository.UpdateAsync(shipment);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Mapper.Map<ShipmentDto>(shipment);
    }

    public async Task<bool> DeleteShipmentAsync(
    int orderWarehouseShipmentId,
    CancellationToken cancellationToken)
    {
        var shipment = await _orderWarehouseShipmentRepository
            .GetByIdAsync(orderWarehouseShipmentId);

        if (shipment == null)
            throw new NotFoundException("Không tìm thấy shipment.");

        var orderWarehouse = await _orderWarehouseRepository
            .GetByIdAsync(shipment.OrderWarehouseId);

        if (orderWarehouse == null)
            throw new NotFoundException("Không tìm thấy OrderWarehouse.");

        // Delete shipment
        await _orderWarehouseShipmentRepository
            .DeleteAsync(orderWarehouseShipmentId);

        // Recalculate summary
        await RecalculateOrderWarehouseSummaryAsync(
            orderWarehouse,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return true;
    }
    public async Task<List<ShipmentDto>> SplitShipmentAsync(
       int orderWarehouseShipmentId,
       SplitShipmentDto request,
       CancellationToken cancellationToken)
    {
        // =========================================================
        // 1. Validate input
        // =========================================================

        ValidateId(orderWarehouseShipmentId);

        if (request == null)
        {
            throw new BadRequestException("Dữ liệu split shipment không được để trống");
        }

        if (request.Parcels == null || request.Parcels.Count == 0)
        {
            throw new BadRequestException(
                "Phải chọn ít nhất một parcel để split");
        }

        foreach (var requestParcel in request.Parcels)
        {
            ValidateId(requestParcel.ParcelId);

            if (requestParcel.Items == null || requestParcel.Items.Count == 0)
            {
                throw new BadRequestException(
                    $"Parcel {requestParcel.ParcelId} không có item để split");
            }

            foreach (var requestItem in requestParcel.Items)
            {
                ValidateId(requestItem.ProductVariantId);

                if (requestItem.Quantity <= 0)
                {
                    throw new BadRequestException(
                        $"Quantity của ProductVariant {requestItem.ProductVariantId} phải lớn hơn 0");
                }
            }
        }

        // =========================================================
        // 2. Get shipment
        // =========================================================

        var shipment = await _orderWarehouseShipmentRepository
            .GetByIdAsync(orderWarehouseShipmentId);

        if (shipment == null)
        {
            throw new NotFoundException(
                "Không tìm thấy thông tin shipment");
        }

        if (shipment.Parcels == null || shipment.Parcels.Count == 0)
        {
            throw new BadRequestException(
                "Shipment không có parcel để split");
        }

        // =========================================================
        // 3. Validate duplicate ParcelId
        // =========================================================

        var duplicatedParcelIds = request.Parcels
            .GroupBy(x => x.ParcelId)
            .Where(x => x.Count() > 1)
            .Select(x => x.Key)
            .ToList();

        if (duplicatedParcelIds.Count > 0)
        {
            throw new BadRequestException(
                $"Parcel bị gửi trùng: {string.Join(", ", duplicatedParcelIds)}");
        }

        // =========================================================
        // 4. Dictionary source parcels
        // =========================================================

        var sourceParcels = shipment.Parcels
            .ToDictionary(x => x.Id);

        // =========================================================
        // 5. Validate Parcel + Item + Quantity
        // =========================================================

        foreach (var requestParcel in request.Parcels)
        {
            if (!sourceParcels.TryGetValue(
                    requestParcel.ParcelId,
                    out var sourceParcel))
            {
                throw new BadRequestException(
                    $"Parcel {requestParcel.ParcelId} không thuộc shipment {orderWarehouseShipmentId}");
            }

            // -----------------------------------------------------
            // Gom duplicate ProductVariantId trong cùng request
            // -----------------------------------------------------

            var requestedItems = requestParcel.Items
                .GroupBy(x => x.ProductVariantId)
                .Select(g => new
                {
                    ProductVariantId = g.Key,
                    Quantity = g.Sum(x => x.Quantity)
                })
                .ToList();

            foreach (var requestedItem in requestedItems)
            {
                var sourceItem = sourceParcel.ParcelItems
                    .FirstOrDefault(x =>
                        x.ProductVariantId ==
                        requestedItem.ProductVariantId);

                if (sourceItem == null)
                {
                    throw new BadRequestException(
                        $"ProductVariant {requestedItem.ProductVariantId} " +
                        $"không nằm trong Parcel {requestParcel.ParcelId}");
                }

                if (requestedItem.Quantity > sourceItem.Quantity)
                {
                    throw new BadRequestException(
                        $"ProductVariant {requestedItem.ProductVariantId} " +
                        $"trong Parcel {requestParcel.ParcelId} " +
                        $"chỉ có {sourceItem.Quantity}, " +
                        $"không thể split {requestedItem.Quantity}");
                }
            }
        }

        // =========================================================
        // 6. Create new Shipment
        // =========================================================

        var newShipment = new OrderWarehouseShipment
        {
            OrderWarehouseId = shipment.OrderWarehouseId,

            // Copy các thông tin chung cần thiết của shipment
            // từ shipment cũ nếu entity của bạn có:
            //
            // Status = ...
            // Note = ...
            // ShippingMethod = ...
            // ...
        };

        // Nếu relationship của bạn có navigation:
        _orderWarehouseShipmentRepository.AddAsync(newShipment);

        // Hoặc nếu repository/UoW của bạn quản lý trực tiếp:
        // await _orderWarehouseShipmentRepository.AddAsync(newShipment);

        // =========================================================
        // 7. Process từng Parcel
        // =========================================================

        foreach (var requestParcel in request.Parcels)
        {
            var sourceParcel = sourceParcels[requestParcel.ParcelId];

            // Gom các item cùng ProductVariantId
            var requestedItems = requestParcel.Items
                .GroupBy(x => x.ProductVariantId)
                .Select(g => new
                {
                    ProductVariantId = g.Key,
                    Quantity = g.Sum(x => x.Quantity)
                })
                .ToList();

            // -----------------------------------------------------
            // 7.1 Create new Parcel
            // -----------------------------------------------------

            var newParcel = new OrderWarehouseParcel
            {
                // Copy các thông tin parcel cần thiết
                //
                // ParcelNumber = ...
                // Weight = ...
                // Length = ...
                // Width = ...
                // Height = ...
                // PackagingSpecId = ...
            };

            newShipment.Parcels.Add(newParcel);

            // -----------------------------------------------------
            // 7.2 Move items
            // -----------------------------------------------------

            foreach (var requestedItem in requestedItems)
            {
                var sourceItem = sourceParcel.ParcelItems
                    .First(x =>
                        x.ProductVariantId ==
                        requestedItem.ProductVariantId);

                // ---------------------------------------------
                // Trừ quantity khỏi Parcel cũ
                // ---------------------------------------------

                sourceItem.Quantity -= requestedItem.Quantity;

                // ---------------------------------------------
                // Tạo ParcelItem mới
                // ---------------------------------------------

                var newParcelItem = new ParcelItem
                {
                    ProductVariantId = sourceItem.ProductVariantId,

                    Quantity = requestedItem.Quantity,

                    // Copy snapshot/data cần thiết từ sourceItem
                    //
                    // ProductName = sourceItem.ProductName,
                    // SKU = sourceItem.SKU,
                    // UnitWeight = sourceItem.UnitWeight,
                    // ...
                };

                newParcel.ParcelItems.Add(newParcelItem);
            }
        }

        // =========================================================
        // 8. Remove empty source Parcel
        // =========================================================

        foreach (var requestParcel in request.Parcels)
        {
            var sourceParcel = sourceParcels[requestParcel.ParcelId];

            var emptyItems = sourceParcel.ParcelItems
                .Where(x => x.Quantity <= 0)
                .ToList();

            foreach (var emptyItem in emptyItems)
            {
                sourceParcel.ParcelItems.Remove(emptyItem);

                // Nếu ParcelItem không được orphan delete tự động
                // thì dùng repository Delete ở đây.
                //
                // await _parcelItemRepository.DeleteAsync(emptyItem);
            }

            if (!sourceParcel.ParcelItems.Any())
            {
                shipment.Parcels.Remove(sourceParcel);

                // Nếu EF không cấu hình orphan delete:
                //
                // await _orderWarehouseParcelRepository
                //     .DeleteAsync(sourceParcel);
            }
        }

        // =========================================================
        // 9. Save
        // =========================================================

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // =========================================================
        // 10. Return
        // =========================================================

        var result = new List<ShipmentDto>();

        // Map bằng AutoMapper nếu project của bạn đang dùng AutoMapper.
        result.Add(_mapper.Map<ShipmentDto>(shipment));
        result.Add(_mapper.Map<ShipmentDto>(newShipment));

        return result;
    }


    // =========================================================
    // PARCEL
    // =========================================================

    public async Task<List<ParcelDto>> GetParcelsAsync(
     int orderWarehouseShipmentId,
     CancellationToken cancellationToken)
    {
        var shipment = await GetShipmentForPackingAsync(
            orderWarehouseShipmentId,
            cancellationToken);

        return shipment.Parcels
            .Select(MapParcelToDto)
            .ToList();
    }

    private ParcelDto MapParcelToDto(Parcel parcel)
    {
        return new ParcelDto
        {
            ParcelId = parcel.Id,

            // Entity hiện tại của bạn chưa có ParcelNumber.
            // Nếu Id đang được dùng làm số thì có thể tạm:
            ParcelNumber = parcel.Id,

            IsManuallyAdjusted = parcel.IsManuallyAdjusted,

            IsOversized = parcel.IsOverSized,

            CalculatedSpec = new ParcelSpecDto
            {
                Width = parcel.ParcelWidth,
                Length = parcel.ParcelLength,
                Height = parcel.ParcelHeight,
                Weight = parcel.ParcelWeight
            },

            FinalSpec = new ParcelSpecDto
            {
                Width = parcel.ParcelWidth,
                Length = parcel.ParcelLength,
                Height = parcel.ParcelHeight,
                Weight = parcel.ParcelWeight
            },

            TotalItemQuantity = parcel.ParcelItems
                .Sum(x => x.Quantity),

            Items = parcel.ParcelItems
                .Select(x => new ParcelItemDto
                {
                    ProductVariantId = x.ProductVariantId,
                    ImageUrl = x.ImageUrl,
                    Quantity = x.Quantity
                })
                .ToList()
        };
    }
    //xem chi tiết thông tin parcel(các thông tin chung chi tiết)
    public async Task<ParcelDto> GetParcelAsync(
     int orderWarehouseShipmentId,
     int parcelId,
     CancellationToken cancellationToken)
    {

        var shipment = await GetShipmentForPackingAsync(
            orderWarehouseShipmentId,
            cancellationToken);

        var parcel = shipment.Parcels
            .FirstOrDefault(x => x.Id == parcelId);

        if (parcel == null)
        {
            throw new NotFoundException(
                $"Không tìm thấy Parcel {parcelId} trong Shipment {orderWarehouseShipmentId}.");
        }

        return MapParcelToDto(parcel);
    }

    public async Task<ParcelDto> CreateParcelAsync(
      int orderWarehouseShipmentId,
      CreateParcelRequest request,
      CancellationToken cancellationToken)
    {
        var shipment = await GetShipmentForPackingAsync(
            orderWarehouseShipmentId,
            cancellationToken);

        if (request == null || request.CreateParcelItems == null || !request.CreateParcelItems.Any())
        {
            throw new BadRequestException(
                "Parcel phải có ít nhất một item.");
        }

        // Lấy OrderWarehouse và allocated items
        var orderWarehouse = await _packingRepository
            .GetOrderWarehouseForPackingAsync(
                shipment.OrderWarehouseId,
                cancellationToken);

        if (orderWarehouse == null)
        {
            throw new NotFoundException(
                "Không tìm thấy OrderWarehouse.");
        }

        // Packed quantity hiện tại
        var packedQuantity = orderWarehouse.Shipments
            .SelectMany(x => x.Parcels)
            .SelectMany(x => x.ParcelItems)
            .GroupBy(x => x.ProductVariantId)
            .ToDictionary(
                x => x.Key,
                x => x.Sum(i => i.Quantity));

        // Gom duplicate ProductVariantId trong request
        var requestedItems = request.CreateParcelItems
            .GroupBy(x => x.ProductVariantId)
            .Select(g => new
            {
                ProductVariantId = g.Key,
                Quantity = g.Sum(x => x.Quantity),
                OrderItemId = g.First().OrderItemId
            })
            .ToList();

        foreach (var requestedItem in requestedItems)
        {
            if (requestedItem.Quantity <= 0)
            {
                throw new BadRequestException(
                    "Quantity phải lớn hơn 0.");
            }

            var allocatedItem = orderWarehouse.Items
                .FirstOrDefault(x =>
                    x.ProductVariantId ==
                    requestedItem.ProductVariantId);

            if (allocatedItem == null)
            {
                throw new BadRequestException(
                    $"ProductVariant {requestedItem.ProductVariantId} " +
                    $"không thuộc OrderWarehouse.");
            }

            var currentPackedQuantity =
                packedQuantity.GetValueOrDefault(
                    requestedItem.ProductVariantId);

            var remainingQuantity =
                allocatedItem.Quantity -
                currentPackedQuantity;

            if (requestedItem.Quantity > remainingQuantity)
            {
                throw new BadRequestException(
                    $"ProductVariant {requestedItem.ProductVariantId} " +
                    $"chỉ còn {remainingQuantity} quantity chưa được đóng gói.");
            }
        }

        // =====================================================
        // Create Parcel
        // =====================================================

        var parcel = new Parcel
        {
            ShipmentId = shipment.Id,

            ParcelEstimationStatus =
                ParcelEstimationStatus.NotCalculated,

            IsManuallyAdjusted = true,
            IsOverSized = false,

            ParcelItems = []
        };

        foreach (var requestedItem in requestedItems)
        {
            parcel.ParcelItems.Add(new ParcelItem
            {
                OrderItemId = requestedItem.OrderItemId,

                ProductVariantId =
                    requestedItem.ProductVariantId,

                Quantity = requestedItem.Quantity
            });
        }

        shipment.Parcels.Add(parcel);

        await _unitOfWork.SaveChangesAsync(
            cancellationToken);

        return MapParcelToDto(parcel);
    }

    public async Task<ParcelDto> UpdateParcelAsync(
      int orderWarehouseShipmentId,
      int parcelId,
      UpdateParcelRequest request,
      CancellationToken cancellationToken)
    {
        var shipment = await GetShipmentForPackingAsync(
            orderWarehouseShipmentId,
            cancellationToken);

        var parcel = shipment.Parcels
            .FirstOrDefault(x => x.Id == parcelId);

        if (parcel == null)
        {
            throw new NotFoundException(
                $"Không tìm thấy Parcel {parcelId}.");
        }

        if (request == null)
        {
            throw new BadRequestException(
                "Request không hợp lệ.");
        }

        var orderWarehouse =
            await _packingRepository.GetOrderWarehouseForPackingAsync(
                shipment.OrderWarehouseId,
                cancellationToken);

        if (orderWarehouse == null)
        {
            throw new NotFoundException(
                "Không tìm thấy OrderWarehouse.");
        }

        var requestedItems = request.UpdateParcelItem
            .GroupBy(x => x.ProductVariantId)
            .Select(g => new
            {
                ProductVariantId = g.Key,
                Quantity = g.Sum(x => x.Quantity)
            })
            .ToList();

        foreach (var item in requestedItems)
        {
            if (item.Quantity <= 0)
            {
                throw new BadRequestException(
                    "Quantity phải lớn hơn 0.");
            }

            var allocatedItem = orderWarehouse.Items
                .FirstOrDefault(x =>
                    x.ProductVariantId ==
                    item.ProductVariantId);

            if (allocatedItem == null)
            {
                throw new BadRequestException(
                    $"ProductVariant {item.ProductVariantId} " +
                    $"không thuộc OrderWarehouse.");
            }
        }

        // =====================================================
        // Tính packed quantity của các Parcel KHÁC
        // =====================================================
        //tính quantity của product đó đc pack bởi parcel khác
        var packedItems = orderWarehouse.Shipments?
     .SelectMany(x => x.Parcels)
     .Where(x => x.Id != parcelId)
     .SelectMany(x => x.ParcelItems)
     .GroupBy(x => x.ProductVariantId)
     .Select(g => new PackingItemDto
     {
         ProductVariantId = g.Key,
         PackedQuantity = g.Sum(x => x.Quantity)
     })
     .ToList() ?? [];

        var packedItemDict = packedItems
  .ToDictionary(
      x => x.ProductVariantId,
      x => x.PackedQuantity);

        foreach (var item in requestedItems)
        {
            var allocatedItem = orderWarehouse.Items
                .First(x =>
                    x.ProductVariantId == item.ProductVariantId);

            var packedByOtherParcels =
                packedItemDict.GetValueOrDefault(
                    item.ProductVariantId,
                    0);

            var maxQuantityForThisParcel =
                allocatedItem.Quantity -
                packedByOtherParcels;

            if (item.Quantity > maxQuantityForThisParcel)
            {
                throw new BadRequestException(
                    $"ProductVariant {item.ProductVariantId} " +
                    $"chỉ có thể có tối đa " +
                    $"{maxQuantityForThisParcel} trong Parcel này.");
            }
        }
        // =====================================================
        // Xóa các ParcelItem cũ
        // =====================================================

        var existingItems =
            parcel.ParcelItems.ToList();

        foreach (var existingItem in existingItems)
        {
            parcel.ParcelItems.Remove(existingItem);
        }

        // =====================================================
        // Tạo lại ParcelItems
        // =====================================================

        foreach (var item in requestedItems)
        {
            var allocatedItem = orderWarehouse.Items
                .First(x =>
                    x.ProductVariantId ==
                    item.ProductVariantId);

            parcel.ParcelItems.Add(new ParcelItem
            {
                OrderItemId = allocatedItem.OrderItemId,

                ProductVariantId =
                    item.ProductVariantId,

                Quantity = item.Quantity
            });
        }

        // Vì contents thay đổi -> calculated spec không còn chắc chắn đúng
        parcel.IsManuallyAdjusted = true;
        parcel.ParcelEstimationStatus =
            ParcelEstimationStatus.NotCalculated;

        await _unitOfWork.SaveChangesAsync(
            cancellationToken);

        return MapParcelToDto(parcel);
    }

    public async Task<bool> DeleteParcelAsync(
      int orderWarehouseShipmentId,
      int parcelId,
      CancellationToken cancellationToken)
    {
        var shipment = await GetShipmentForPackingAsync(
            orderWarehouseShipmentId,
            cancellationToken);

        var parcel = shipment.Parcels
            .FirstOrDefault(x => x.Id == parcelId);

        if (parcel == null)
        {
            throw new NotFoundException(
                $"Không tìm thấy Parcel {parcelId}.");
        }

        shipment.Parcels.Remove(parcel);

        await _unitOfWork.SaveChangesAsync(
            cancellationToken);

        return true;
    }

    // =========================================================
    // PARCEL SPLIT / MERGE
    // =========================================================

    public async Task<List<ParcelDto>> SplitParcelAsync(
    int orderWarehouseShipmentId,
    int parcelId,
    SplitParcelRequest request,
    CancellationToken cancellationToken)
{
    if (request == null || request.ParcelItems == null ||
        !request.ParcelItems.Any())
    {
        throw new BadRequestException(
            "Danh sách sản phẩm cần split không được rỗng.");
    }

    var shipment = await GetShipmentForPackingAsync(
        orderWarehouseShipmentId,
        cancellationToken);

    var parcel = shipment.Parcels
        .FirstOrDefault(x => x.Id == parcelId);

    if (parcel == null)
    {
        throw new NotFoundException(
            $"Không tìm thấy Parcel {parcelId}.");
    }

    if (!parcel.ParcelItems.Any(x => x.Quantity > 0))
    {
        throw new BadRequestException(
            "Parcel không có sản phẩm để phân chia.");
    }

    // Gom ProductVariant trùng nhau
    var requestedItems = request.ParcelItems
        .GroupBy(x => x.ProductVariantId)
        .Select(g => new
        {
            ProductVariantId = g.Key,
            Quantity = g.Sum(x => x.Quantity)
        })
        .ToList();

    // Dictionary source item
    var sourceItems = parcel.ParcelItems
        .ToDictionary(x => x.ProductVariantId);

    // Validate
    foreach (var item in requestedItems)
    {
        if (item.Quantity <= 0)
        {
            throw new BadRequestException(
                "Quantity phải lớn hơn 0.");
        }

        if (!sourceItems.TryGetValue(
                item.ProductVariantId,
                out var sourceItem))
        {
            throw new BadRequestException(
                $"ProductVariant {item.ProductVariantId} " +
                $"không tồn tại trong Parcel.");
        }

        if (item.Quantity > sourceItem.Quantity)
        {
            throw new BadRequestException(
                $"ProductVariant {item.ProductVariantId} " +
                $"chỉ có {sourceItem.Quantity} " +
                $"trong Parcel.");
        }
    }

    // Tạo Parcel mới
    var newParcel = new Parcel
    {
        ShipmentId = parcel.ShipmentId,
        ParcelEstimationStatus =
            parcel.ParcelEstimationStatus,
        IsManuallyAdjusted = true,
        IsOverSized = parcel.IsOverSized
    };

    // Move quantity từ Parcel cũ sang Parcel mới
    foreach (var item in requestedItems)
    {
        var sourceItem = sourceItems[item.ProductVariantId];

        sourceItem.Quantity -= item.Quantity;

        newParcel.ParcelItems.Add(new ParcelItem
        {
            OrderItemId = sourceItem.OrderItemId,
            ProductId = sourceItem.ProductId,
            ProductVariantId = sourceItem.ProductVariantId,
            Quantity = item.Quantity
        });
    }

    // Xóa item có quantity = 0
    var emptyItems = parcel.ParcelItems
        .Where(x => x.Quantity <= 0)
        .ToList();

    foreach (var item in emptyItems)
    {
        parcel.ParcelItems.Remove(item);
    }

    parcel.IsManuallyAdjusted = true;
    parcel.ParcelEstimationStatus =
        parcel.ParcelEstimationStatus;

    shipment.Parcels.Add(newParcel);

    await _unitOfWork.SaveChangesAsync(
        cancellationToken);

    return shipment.Parcels
        .Select(MapParcelToDto)
        .ToList();
}

 public async Task<List<ParcelDto>> MergeParcelsAsync(
    int orderWarehouseShipmentId,
    MergeParcelRequest request,
    CancellationToken cancellationToken)
{
    // =====================================================
    // 1. Validate request
    // =====================================================

    if (request == null || request.Parcels.Count < 2)
    {
        throw new BadRequestException(
            "At least two parcels are required to merge.");
    }

    var parcelIds = request.Parcels
        .Select(x => x.ParcelId)
        .Distinct()
        .ToList();

    if (parcelIds.Count < 2)
    {
        throw new BadRequestException(
            "At least two different parcels are required to merge.");
    }

    // =====================================================
    // 2. Get shipment
    // =====================================================

    var shipment =
        await _packingRepository.GetShipmentForPackingAsync(
            orderWarehouseShipmentId,
            cancellationToken);

    if (shipment == null)
    {
        throw new NotFoundException(
            "Order warehouse shipment was not found.");
    }

    // =====================================================
    // 3. Get selected parcels
    // =====================================================

    var selectedParcels = shipment.Parcels
        .Where(x => parcelIds.Contains(x.Id))
        .ToList();

    if (selectedParcels.Count != parcelIds.Count)
    {
        throw new BadRequestException(
            "One or more parcels do not belong to this shipment.");
    }

    // =====================================================
    // 4. Check parcel type
    // =====================================================

    var parcelTypes = selectedParcels
        .Select(x => x.IsOverSized)
        .Distinct()
        .ToList();

    if (parcelTypes.Count > 1)
    {
        throw new BadRequestException(
            "Normal and oversized parcels cannot be merged.");
    }

    // =====================================================
    // 5. Get ALL items from selected parcels
    // =====================================================

    var mergedItems = selectedParcels
        .SelectMany(x => x.ParcelItems)
        .GroupBy(x => new
        {
            x.OrderItemId,
            x.ProductId,
            x.ProductVariantId
        })
        .Select(g => new
        {
            g.Key.OrderItemId,
            g.Key.ProductId,
            g.Key.ProductVariantId,
            Quantity = g.Sum(x => x.Quantity)
        })
        .ToList();

    if (mergedItems.Count == 0)
    {
        throw new BadRequestException(
            "Selected parcels do not contain any items.");
    }

    // =====================================================
    // 6. Create new parcel
    // =====================================================

    var newParcel = new Parcel
    {
        ShipmentId = shipment.Id,

        IsOverSized = selectedParcels
            .First()
            .IsOverSized,

        IsManuallyAdjusted = false,

        ParcelEstimationStatus =
            ParcelEstimationStatus.NotCalculated,

        ParcelItems = []
    };

    // =====================================================
    // 7. Create ParcelItems
    // =====================================================

    foreach (var item in mergedItems)
    {
        newParcel.ParcelItems.Add(
            new ParcelItem
            {
                OrderItemId = item.OrderItemId,
                ProductId = item.ProductId,
                ProductVariantId = item.ProductVariantId,
                Quantity = item.Quantity
            });
    }

    // =====================================================
    // 8. Calculate new parcel spec
    // =====================================================

    await _parcelCalculationService.CalculateParcelSpecAsync(
        newParcel,
        cancellationToken);

    // =====================================================
    // 9. Add new parcel
    // =====================================================

    shipment.Parcels.Add(newParcel);

    // =====================================================
    // 10. Delete old parcels
    // =====================================================

    foreach (var parcel in selectedParcels)
    {
        _packingRepository.RemoveParcel(parcel);
    }

    // =====================================================
    // 11. Save
    // =====================================================

    await _unitOfWork.SaveChangesAsync(
        cancellationToken);

    // =====================================================
    // 12. Return current parcels
    // =====================================================

    return shipment.Parcels
        .Where(x => !selectedParcels.Contains(x))
        .Select(MapParcelToDto)
        .ToList();
}

    // =========================================================
    // PARCEL SPEC
    // =========================================================
    //update actual spec
   public async Task<ParcelDto> UpdateParcelSpecAsync(
    int orderWarehouseShipmentId,
    int parcelId,
    UpdateParcelSpecRequest request,
    CancellationToken cancellationToken)
{
    var shipment =
        await _orderWarehouseShipmentRepository
            .GetByIdAsync(orderWarehouseShipmentId);

    if (shipment == null)
        throw new NotFoundException("Shipment không tìm thấy.");

    var parcel = shipment.Parcels
        .FirstOrDefault(x => x.Id == parcelId);

    if (parcel == null)
        throw new NotFoundException("Kiện hàng không tìm thấy.");

    if (request.ActualWidth <= 0 ||
        request.ActualHeight <= 0 ||
        request.ActualLength <= 0 ||
        request.ActualWeight <= 0)
    {
        throw new BadRequestException(
            "Kích thước và trọng lượng phải lớn hơn 0.");
    }

    parcel.Width = request.ActualWidth;
    parcel.Height = request.ActualHeight;
    parcel.Length = request.ActualLength;
    parcel.Weight = request.ActualWeight;

    parcel.IsManuallyAdjusted = true;
    // Spec đã thay đổi → rate cũ không còn đáng tin cậy
    

    await _unitOfWork.SaveChangesAsync(cancellationToken);

    return MapParcelToDto(parcel);
}
private PurchasedShippingRateDto?
    BuildPurchasedRate(
        OrderWarehouseShipmentProvider? shipmentProvider,
        OrderWarehouseShipment shipment)
{
    if (shipmentProvider == null ||
        shipmentProvider.Parcels == null ||
        shipmentProvider.Parcels.Count == 0)
    {
        return null;
    }

    var purchasedParcels =
        shipmentProvider.Parcels
            .Where(x =>
                x.ActualRate.HasValue &&
                !string.IsNullOrEmpty(
                    x.ExternalRateId))
            .ToList();

    if (purchasedParcels.Count == 0)
        return null;

    var first =
        purchasedParcels.First();

    return new PurchasedShippingRateDto
    {
        // Nếu bạn lưu ExternalOrderId ở provider
        ExternalOrderId =
            shipmentProvider.ExternalOrderId,

        Method =
            shipment.CheckoutShippingMethodType,

        Carrier =
            first.Carrier ?? string.Empty,

        Service =
            first.Service ?? string.Empty,

        Rate =
            purchasedParcels.Sum(x =>
                x.ActualRate ?? 0),

        Currency =
            purchasedParcels
                .Select(x => x.Currency)
                .Distinct()
                .SingleOrDefault()
            ?? string.Empty,

        Parcels =
            purchasedParcels
                .Select(x => new PurchasedParcelRateDto
                {
                    ParcelId =
                        x.OrderWarehouseShipmentParcelId,

                    ExternalShipmentId =
                        x.ExternalShipmentId,

                    ExternalRateId =
                        x.ExternalRateId,

                    Rate =
                        x.ActualRate ?? 0,

                    Currency =
                        x.Currency ?? string.Empty,

                    Carrier =
                        x.Carrier ?? string.Empty,

                    Service =
                        x.Service ?? string.Empty,

                    TrackingNumber =
                        x.TrackingNumber,

                    TrackingUrl =
                        x.TrackingUrl,

                    LabelUrl =
                        x.LabelUrl
                })
                .ToList()
    };
}
public async Task<ShipmentManagementModelData> ConfirmPackingShipmentAsync(
    int orderWarehouseShipmentId,
    CancellationToken cancellationToken)
{
    var shipment =
        await _orderWarehouseShipmentRepository
            .GetByIdAsync(orderWarehouseShipmentId);

    if (shipment == null)
        throw new NotFoundException("Shipment không tìm thấy.");

    if (shipment.PackingStatus == ShipmentPackingStatus.PackingConfirmed)
        throw new BadRequestException(
            "Shipment này đã được xác nhận đóng gói.");

    var parcels =
        await _parcelRepository
            .GetParcelsByShipmentId(orderWarehouseShipmentId);

    if (parcels == null || !parcels.Any())
        throw new BadRequestException(
            "Shipment phải có ít nhất một parcel.");

    // ============================================
    // 1. LOCK PACKING
    // ============================================

    shipment.PackingStatus =
        ShipmentPackingStatus.PackingConfirmed;
    
    foreach(var parcel in shipment.Parcels)
        {
            parcel.Status = ParcelStatus.PackingConfirmed;
        }
        //cập nhật status cho mọi cấp của order
    await _fulfillmentService.RecalculateStatuses(shipment.OrderWarehouse.Order);

    await _unitOfWork.SaveChangesAsync(cancellationToken);

    // ============================================
    // 2. MANUALLY ADJUSTED
    // ============================================

    if (shipment.IsManuallyAdjusted)
    {
        return await GetRatesAsync(
            orderWarehouseShipmentId,
            cancellationToken);
    }

    // ============================================
    // 3. SYSTEM ESTIMATED
    // ============================================

    return await GetShipmentManagementAsync(
        orderWarehouseShipmentId,
        cancellationToken);
}
//api- admin chọn rate nào ở fe thì cache sẽ chọn selectedRate tương ứng
public async Task<ShipmentManagementModelData>
    SelectShippingRateAsync(
        int shipmentId,
        string rateId,
        CancellationToken cancellationToken)
{
    // ============================================
    // 1. GET CACHE
    // ============================================

    var cache =
        await _redisService.GetAsync<ShipmentManagementCache>(
            RedisKeys.ShipmentManagement(shipmentId));

    if (cache == null)
    {
        throw new BadRequestException(
            "Shipping rates đã hết hạn. Vui lòng lấy rates lại.");
    }

    // ============================================
    // 2. FIND SELECTED RATE
    // ============================================

    var selectedRate =
        cache.ActualRates.Rates
            .FirstOrDefault(x =>
                x.RateId == rateId);

    if (selectedRate == null)
    {
        throw new BadRequestException(
            "Shipping rate không tồn tại hoặc đã hết hạn.");
    }

    // ============================================
    // 3. SAVE SELECTED RATE
    // ============================================

    cache.SelectedRateId =rateId;

    await _redisService.SetAsync(
        RedisKeys.ShipmentManagement(shipmentId),
        cache,
        TimeSpan.FromMinutes(30));

    // ============================================
    // 4. RETURN
    // ============================================

    return await GetShipmentManagementAsync(
        shipmentId,
        cancellationToken);
}

public async Task<ShipmentManagementModelData> GetRatesAsync(
    int orderWarehouseShipmentId,
    CancellationToken cancellationToken)
{
    var shipment =
        await _orderWarehouseShipmentRepository
            .GetByIdAsync(orderWarehouseShipmentId);

    if (shipment == null)
        throw new NotFoundException(
            "Shipment không tìm thấy.");

    if (shipment.PackingStatus !=
        ShipmentPackingStatus.PackingConfirmed)
    {
        throw new BadRequestException(
            "Shipment chưa được confirm packing.");
    }

    var orderWarehouse =
        await _orderWarehouseRepository
            .GetByIdAsync(shipment.OrderWarehouseId);

    if (orderWarehouse == null)
        throw new NotFoundException(
            "Không tìm thấy thông tin order warehouse.");

    var shipmentParcels =
        await _parcelRepository
            .GetParcelsByShipmentId(
                orderWarehouseShipmentId);

    if (shipmentParcels == null ||
        !shipmentParcels.Any())
    {
        throw new BadRequestException(
            "Shipment phải có kiện hàng mới lấy rate được.");
    }

    // ============================================
    // BUILD PARCEL SPECS
    // ============================================

    var parcelSpecs =
        shipmentParcels
            .Select(x => new ParcelSpecDto
            {
                TotalWeight = x.Weight,
                Height = x.Height,
                Length = x.Length,
                Width = x.Width
            })
            .ToList();

    // ============================================
    // GET LATEST SHIPPING RATES
    // ============================================

    var actualShippingResponse =
        await _shippingAllocationService
            .GetAndRecalculateLatestShippingRates(
                orderWarehouse.UserAddress,
                orderWarehouse.Warehouse,
                parcelSpecs,
                cancellationToken);

    // ============================================
    // SAVE TEMPORARY MANAGEMENT CACHE
    // ============================================

    var shipmentManagementCache =
        new ShipmentManagementCache
        {
            ShipmentId = shipment.Id,

            ActualRates =
                actualShippingResponse,

            SelectedRateId = null,

            RateCalculatedAt =
                DateTime.UtcNow
        };

    await _redisService.SetAsync(
        RedisKeys.ShipmentManagement(shipment.Id),
        shipmentManagementCache,
        TimeSpan.FromMinutes(30));

    // ============================================
    // CHECKOUT RATE
    // ============================================

    var checkoutShippingCost =
        shipmentParcels
            .SelectMany(parcel => parcel.ParcelItems)
            .Sum(parcelItem =>
                parcelItem.Quantity *
                parcelItem.OrderWarehouseItem
                    .CheckoutShippingRatePerUnit);

    var checkoutInfo =
        new CheckoutShippingInfoDto
        {
            Method =
                shipment.CheckoutShippingMethodType,

            Carrier =
                shipment.CheckoutCarrier,

            Service =
                shipment.CheckoutService,

            DeliveryDays =
                shipment.CheckoutDeliveryDays,

            Rate =
                checkoutShippingCost,

            Currency =
                shipment.CheckoutShippingCurrency,

            DeliveryDateGuaranteed =
                shipment.CheckoutDeliveryDateGuaranteed
        };

    // ============================================
    // RETURN
    // ============================================

    return new ShipmentManagementModelData
    {
        OrderWarehouseId =
            shipment.OrderWarehouseId,

        ShipmentId =
            shipment.Id,

        TrackingNumber =
            shipment.TrackingCode,

        LabelUrl =
            shipment.LabelUrl,

        AvailableRates =
            actualShippingResponse,

        PurchasedRate =
            null,

        CheckoutRate =
            checkoutInfo,

        Parcels =
            shipmentParcels.ToList(),

        LabelPurchasedAt =
            shipment.LabelPurchasedAt,

        ShippingStatus =
            shipment.ShippingStatus
    };
}

private async Task<ShipmentManagementModelData>
    GetShipmentManagementAsync(
        int orderWarehouseShipmentId,
        CancellationToken cancellationToken)
{
    // ==========================================
    // GET SHIPMENT
    // ==========================================

    var shipment =
        await _orderWarehouseShipmentRepository
            .GetByIdAsync(orderWarehouseShipmentId);

    if (shipment == null)
        throw new NotFoundException(
            "Shipment không tìm thấy.");

    // ==========================================
    // GET PARCELS
    // ==========================================

    var parcels =
        await _parcelRepository
            .GetParcelsByShipmentId(
                orderWarehouseShipmentId);

    if (parcels == null || !parcels.Any())
    {
        throw new BadRequestException(
            "Shipment phải có ít nhất một parcel.");
    }

    // ==========================================
    // CHECKOUT RATE
    // ==========================================

    var checkoutShippingCost =
        parcels
            .SelectMany(x => x.ParcelItems)
            .Sum(x =>
                x.Quantity *
                x.OrderWarehouseItem
                    .CheckoutShippingRatePerUnit);

    var checkoutRate =
        new CheckoutShippingInfoDto
        {
            Method =
                shipment.CheckoutShippingMethodType,

            Carrier =
                shipment.CheckoutCarrier,

            Service =
                shipment.CheckoutService,

            DeliveryDays =
                shipment.CheckoutDeliveryDays,

            Rate =
                checkoutShippingCost,

            Currency =
                shipment.CheckoutShippingCurrency,

            DeliveryDateGuaranteed =
                shipment.CheckoutDeliveryDateGuaranteed
        };

    // ==========================================
    // PURCHASED RATE
    // ==========================================

    var shipmentProvider =
        await _orderWarehouseShipmentProviderRepository
            .GetByShipmentIdAsync(
                shipment.Id,
                cancellationToken);

    var purchasedRate =
        BuildPurchasedRate(
            shipmentProvider,
            shipment);

    // ==========================================
    // AVAILABLE RATES
    // ==========================================
    //
    // AvailableRates chỉ tồn tại trong Redis.
    //
    // - Cache còn  -> trả rates
    // - Cache hết  -> null
    //
    // Không tự động gọi provider ở đây.
    // Admin phải bấm Get Rates để lấy rates mới.
    // ==========================================

    var shipmentManagementCache =
        await _redisService.GetAsync<ShipmentManagementCache>(
            RedisKeys.ShipmentManagement(shipment.Id));

    var availableRates =
        shipmentManagementCache?.ActualRates;

    // ==========================================
    // RETURN
    // ==========================================

    return new ShipmentManagementModelData
    {
        OrderWarehouseId =
            shipment.OrderWarehouseId,

        ShipmentId =
            shipment.Id,

        TrackingNumber =
            shipment.TrackingCode,

        LabelUrl =
            shipment.LabelUrl,

        IsManuallyAdjusted =
            shipment.IsManuallyAdjusted,

        // Snapshot lúc checkout
        CheckoutRate =
            checkoutRate,

        // Rate thực sự đã mua label
        PurchasedRate =
            purchasedRate,

        // Rate tạm thời từ Redis
        // null nếu cache hết hạn
        AvailableRates =
            availableRates,

        Parcels =
            parcels.ToList(),

        LabelPurchasedAt =
            shipment.LabelPurchasedAt,

        ShippingStatus =
            shipment.ShippingStatus
    };
}
    // =========================================================
    // SHIPPING RATE
    // =========================================================
//sau khi sắp xếp xong, admin kho bấm get label => chuyển màn hình quản lý shipment, shipment này sẽ khóa lại và ko cho thao tác crud cập nhật đóng gói nữa mà sẽ phục vụ mục đích mua label, quản lý shipping lifecyle

 public async Task<ShipmentManagementModelData> BuyLabel(
    int orderWarehouseShipmentId,
    string rateId,
    CancellationToken token)
{
    // ==========================================
    // 1. GET SHIPMENT
    // ==========================================

    var shipment =
        await _orderWarehouseShipmentRepository
            .GetByIdAsync(orderWarehouseShipmentId);

    if (shipment == null)
        throw new NotFoundException(
            "Không tìm thấy shipment.");

    // ==========================================
    // 2. VALIDATE SHIPMENT
    // ==========================================

    if (shipment.ShipmentPackingStatus
        != ShipmentPackingStatus.PackingConfirmed)
    {
        throw new BadRequestException(
            "Shipment phải được xác nhận đóng gói " +
            "mới có thể mua label.");
    }

    if (shipment.Parcels == null ||
        shipment.Parcels.Count == 0)
    {
        throw new BadRequestException(
            "Shipment chưa có parcel.");
    }

    if (shipment.ShippingStatus
        == ShippingStatus.LabelPurchased)
    {
        throw new BadRequestException(
            "Shipment đã mua label.");
    }

    // ==========================================
    // 3. GET SHIPMENT MANAGEMENT CACHE
    // ==========================================

    var cache =
        await _redisService.GetAsync<ShipmentManagementCache>(
            RedisKeys.ShipmentManagement(
                orderWarehouseShipmentId));

    if (cache == null)
    {
        throw new BadRequestException(
            "Shipping rates đã hết hạn. " +
            "Vui lòng lấy rates lại.");
    }

    if (cache.ShipmentId
        != orderWarehouseShipmentId)
    {
        throw new BadRequestException(
            "Thông tin shipping rate không thuộc shipment này.");
    }

    // ==========================================
    // 4. FIND SELECTED RATE
    // ==========================================

    var selectedRate =
        cache.ActualRates.Rates
            .FirstOrDefault(x =>
                x.RateId == rateId);

    if (selectedRate == null)
    {
        throw new BadRequestException(
            "Shipping rate không tồn tại hoặc đã hết hạn.");
    }

    // ==========================================
    // 5. BUILD BUY LABEL REQUEST
    // ==========================================

    var buyLabelRequest =
        new BuyLabelRequest
        {
            OrderWarehouseShipmentId =
                shipment.Id,

            ExternalOrderId =
                cache.ActualRates.ExternalOrderId,

            Parcels = []
        };

    foreach (var parcel in shipment.Parcels)
    {
        var externalShipment =
            cache.ActualRates.Shipments
                .FirstOrDefault(x =>
                    x.ParcelId == parcel.Id);

        if (externalShipment == null)
        {
            throw new InvalidOperationException(
                $"Không tìm thấy external shipment " +
                $"cho parcel {parcel.Id}.");
        }

        buyLabelRequest.Parcels.Add(
            new ParcelBuyLabelRequest
            {
                ParcelId = parcel.Id,

                ExternalShipmentId =
                    externalShipment.ShipmentId,

                ExternalRateId =
                    selectedRate.RateId,

                RequestBody =
                    new LabelBuyRequestBody
                    {
                        Carrier =
                            selectedRate.Carrier,

                        Service =
                            selectedRate.Service
                    }
            });
    }

    // ==========================================
    // 6. BUY LABEL
    // ==========================================

    var result =
        await _shippingCalculationService
            .BuyLabelAsync(
                buyLabelRequest,
                token);

    if (result == null ||
        result.ExternalShipments == null ||
        result.ExternalShipments.Count == 0)
    {
        throw new InvalidOperationException(
            "Provider không trả về thông tin label.");
    }

    // ==========================================
    // 7. VALIDATE PROVIDER RESPONSE
    // ==========================================

    if (result.ExternalShipments.Count
        != shipment.Parcels.Count)
    {
        throw new InvalidOperationException(
            "Số lượng external shipment không khớp " +
            "với số lượng parcel.");
    }

    var systemParcelIds =
        shipment.Parcels
            .Select(x => x.Id)
            .ToHashSet();

    var returnedParcelIds =
        result.ExternalShipments
            .Select(x => x.ParcelId)
            .ToHashSet();

    if (!systemParcelIds.SetEquals(
            returnedParcelIds))
    {
        throw new InvalidOperationException(
            "Danh sách parcel trả về từ provider " +
            "không khớp với shipment.");
    }

    // ==========================================
    // 8. GET PROVIDER MAPPING
    // ==========================================

    var shipmentProvider =
        await _orderWarehouseShipmentProviderRepository
            .GetByShipmentIdAsync(
                shipment.Id,
                token);

    if (shipmentProvider == null)
    {
        throw new InvalidOperationException(
            "Không tìm thấy provider mapping.");
    }

    var parcelProviders =
        shipmentProvider.Parcels
            .ToDictionary(
                x => x.OrderWarehouseShipmentParcelId);

    // ==========================================
    // 9. UPDATE EACH PARCEL
    // ==========================================

    foreach (var externalShipment
             in result.ExternalShipments)
    {
        if (!parcelProviders.TryGetValue(
                externalShipment.ParcelId,
                out var parcelProvider))
        {
            throw new InvalidOperationException(
                $"Không tìm thấy provider mapping " +
                $"cho parcel {externalShipment.ParcelId}.");
        }

        var parcel =
            shipment.Parcels.First(x =>
                x.Id == externalShipment.ParcelId);

        // -------------------------------
        // Parcel
        // -------------------------------

        parcel.Status =
            ParcelStatus.LabelPurchased;

        // -------------------------------
        // Provider mapping
        // -------------------------------

        parcelProvider.ExternalShipmentId =
            externalShipment.ExternalShipmentId;

        parcelProvider.ExternalRateId =
            externalShipment.ExternalRateId;

        parcelProvider.ActualRate =
            externalShipment.ActualRate;

        parcelProvider.Currency =
            externalShipment.Currency;

        parcelProvider.Carrier =
            externalShipment.Carrier;

        parcelProvider.Service =
            externalShipment.Service;

        parcelProvider.TrackingNumber =
            externalShipment.TrackingCode;

        parcelProvider.TrackingUrl =
            externalShipment.TrackingUrl;

        parcelProvider.LabelUrl =
            externalShipment.LabelUrl;
    }

    // ==========================================
    // 10. UPDATE SHIPMENT
    // ==========================================

    shipment.ActualShippingRate =
        result.ExternalShipments
            .Sum(x => x.ActualRate);

    shipment.ActualShippingCurrency =
        result.ExternalShipments
            .Select(x => x.Currency)
            .Distinct()
            .SingleOrDefault();

    shipment.LabelPurchasedAt =
        DateTime.UtcNow;

    shipment.ShippingStatus =
        ShippingStatus.LabelPurchased;

    // ==========================================
    // 11. UPDATE ORDER WAREHOUSE
    // ==========================================

    var orderWarehouse =
        shipment.OrderWarehouse;

    if (orderWarehouse == null)
    {
        throw new InvalidOperationException(
            "Không tìm thấy OrderWarehouse.");
    }

    var shipments =
        await _orderWarehouseShipmentRepository
            .GetByOrderWarehouseIdAsync(
                shipment.OrderWarehouseId,
                token);

    var allLabelPurchased =
        shipments.All(x =>
            x.ShippingStatus
            == ShippingStatus.LabelPurchased);

    if (allLabelPurchased)
    {
        orderWarehouse.ActualTotalShippingCost =
            shipments.Sum(x =>
                x.ActualShippingRate ?? 0);
    }

    // ==========================================
    // 12. RECALCULATE FULFILLMENT STATUS
    // ==========================================

    await _fulfillmentService
        .RecalculateStatuses(
            orderWarehouse.Order);

    // ==========================================
    // 13. SAVE DATABASE
    // ==========================================

    await _unitOfWork
        .SaveChangesAsync(token);

    // ==========================================
    // 14. DELETE TEMPORARY RATE CACHE
    // ==========================================

    await _redisService.DeleteAsync(
        RedisKeys.ShipmentManagement(
            orderWarehouseShipmentId));

    // ==========================================
    // 15. RETURN FRESH MANAGEMENT DATA
    // ==========================================

    return await GetShipmentManagementAsync(
        orderWarehouseShipmentId,
        token);
}
   //

   

    private async Task RecalculateOrderWarehouseSummaryAsync(
    OrderWarehouse orderWarehouse,
    CancellationToken cancellationToken)
    {
        orderWarehouse.ShipmentCount =
            orderWarehouse.Shipments.Count;

        orderWarehouse.ParcelCount =
            orderWarehouse.Shipments
                .SelectMany(x => x.Parcels)
                .Count();

        orderWarehouse.ActualShippingCost =
            orderWarehouse.Shipments
                .Where(x => x.FulfillmentShippingRate.HasValue)
                .Sum(x => x.FulfillmentShippingRate!.Value);
    }

    private void ValidateId(int id)
    {
        if (id <= 0) throw new BadRequestException("Id ko hợp lệ.");
    }

    private ParcelPackagingSpec RecalculatePackagingSpecs(List<ParcelItem> parcelItems)
    {
        return new ParcelPackagingSpec
        {
            TotalWeight = parcelItems.Sum(x => x.Weight)
        };
    }

    private bool IsParcelOverSized(ParcelSystemConfig config, PackagingSpec spec)
    {
        return spec.Weight >= config.MaxParcelWeight
               && spec.Height >= config.MaxParcelHeight
               && spec.Width >= config.MaxParcelWidth
               && spec.Length >= config.MaxParcelLength;
    }
    private async Task<OrderWarehouseShipment> GetShipmentForPackingAsync(
        int shipmentId,
        CancellationToken cancellationToken)
    {
        ValidateId(shipmentId);

        var shipment =
            await _packingRepository.GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        if (shipment == null)
        {
            throw new NotFoundException(
                "Không tìm thấy shipment.");
        }

        return shipment;
    }

    //lấy danh sách các shipment của các orderWarehouse need replacement(buy lại label)
       public async Task<List<ShipmentNeedReplacementDto>>
    GetShipmentsNeedReplacementAsync()
{
    var warehouseId = _currentWarehouseService.WarehouseId;

    if (warehouseId == null)
        throw new BadRequestException(
            "Tài khoản hiện tại không thuộc warehouse nào.");

    var shipments =
        await _orderWarehouseRepository
            .GetShipmentsNeedReplacementAsync(warehouseId);

    return _mapper.Map<
        List<ShipmentNeedReplacementDto>>(shipments);
}

private ShippingRateResponse BuildPurchasedRateResponse(
    LabelBoughtResult result)
{
    var firstShipment =
        result.ExternalShipments.FirstOrDefault();

    if (firstShipment == null)
    {
        throw new InvalidOperationException(
            "Không có shipment nào được mua label.");
    }

    return new ShippingRateResponse
    {
        ExternalOrderId = null,

        Shipments =
            result.ExternalShipments
                .Select(x => new ShippingRateShipmentResult
                {
                    ShipmentId =
                        x.ExternalShipmentId
                })
                .ToList(),

        Rates =
            result.ExternalShipments
                .Select(x => new ShippingRateResultClassified
                {
                    RateId =
                        x.ExternalRateId,

                    Method =
                        x.Method,

                    Service =
                        x.Service,

                    Carrier =
                        x.Carrier,

                    Rate =
                        x.Rate,

                    Currency =
                        x.Currency,

                    DeliveryDays =
                        x.DeliveryDays,

                    DeliveryDateGuaranteed =
                        x.DeliveryDateGuaranteed
                })
                .ToList()
    };
}
}