using es;
using InteractHub.Api.Infrastructure.Redis;
using Microsoft.AspNetCore.Http.HttpResults;

namespace InteractHub.Api.Services;

public class AfterSalesService : IAfterSalesService
{
    // ============================================================
    // DEPENDENCIES
    // ============================================================

    private readonly IAfterSalesRepository _afterSalesRepository;

    public AfterSalesService(
        IAfterSalesRepository afterSalesRepository)
    {
        _afterSalesRepository = afterSalesRepository;
    }


    // ============================================================
    // GET ALL AFTER-SALES
    // Admin / Warehouse
    // ============================================================

    public async Task<PagedResult<AfterSalesDto>> GetAllAfterSalesAsync(
      AfterSalesQueryDto request,
      CancellationToken cancellationToken)
    {
        var afterSales =
            await _afterSalesRepository.QueryAfterSalesAsync(
                request,
                cancellationToken);

        return _mapper.Map<PagedResult<AfterSalesDto>>(afterSales);
    }


    // ============================================================
    // GET MY AFTER-SALES
    // Customer
    // ============================================================

    public async Task<PagedResult<AfterSalesDto>> GetMyAfterSalesAsync(
      AfterSalesQueryDto request,
      CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;

        var myAfterSales =
            await _afterSalesRepository.QueryByUserIdAsync(
                userId,
                request,
                cancellationToken);

        return _mapper.Map<PagedResult<AfterSalesDto>>(myAfterSales);
    }


    // ============================================================
    // GET AFTER-SALES DETAIL
    // Customer / Admin / Warehouse
    // ============================================================

    //chia quyen tranh viec, user 1 nhan id user khac xem duoc request cua user khac
    public async Task<AfterSaleDetailDto> GetAfterSalesByIdAsync(
        int afterSalesId,
        CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;
        var role = _currentUserService.Role;

        AfterSales? afterSale;

        if (role == "Customer")
        {
            afterSale =
                await _afterSalesRepository.GetByIdForUserAsync(
                    afterSalesId,
                    userId,
                    cancellationToken);

            if (afterSale == null)
                throw new NotFoundException(
                    "Không tìm thấy yêu cầu after-sale.");
        }
        else
        {
            afterSale =
                await _afterSalesRepository.GetByIdAsync(
                    afterSalesId,
                    cancellationToken);
        }

        if (afterSale == null)
            throw new NotFoundException(
                "Không tìm thấy yêu cầu after-sale.");

        return _mapper.Map<AfterSaleDetailDto>(afterSale);
    }

    // ============================================================
    // CREATE RETURN REQUEST
    // Customer
    // ============================================================

    public async Task<AfterSaleDetailDto> CreateReturnRequestAsync(
     ReturnRequestModel request,
     CancellationToken cancellationToken)
    {
        // ============================================================
        // 1. GET CURRENT USER
        // ============================================================

        var userId = _currentUserService.UserId;


        // ============================================================
        // 2. GET ORDER
        // ============================================================

        var order = await _orderRepository.GetByIdAsync(
            request.OrderId,
            cancellationToken);

        if (order == null)
            throw new NotFoundException(
                "Không tìm thấy order.");


        // ============================================================
        // 3. CHECK ORDER OWNERSHIP
        // ============================================================

        if (order.UserId != userId)
            throw new ForbiddenException(
                "Order không thuộc về người dùng hiện tại.");


        // ============================================================
        // 4. GET ORDER ITEM
        // ============================================================

        var orderItem = order.OrderItems.FirstOrDefault(x =>
            x.Id == request.OrderItemId &&
            x.ProductVariantId == request.ProductVariantId);

        if (orderItem == null)
            throw new NotFoundException(
                "OrderItem không thuộc order hoặc ProductVariant không khớp.");


        // ============================================================
        // 5. CHECK PICKUP ADDRESS
        // ============================================================

        var pickupAddress = await _userAddressRepository.GetByIdAsync(
            request.PickUpAddressId,
            cancellationToken);

        if (pickupAddress == null)
            throw new NotFoundException(
                "Không tìm thấy địa chỉ lấy hàng.");

        if (pickupAddress.UserId != userId)
            throw new ForbiddenException(
                "Bạn không có quyền sử dụng địa chỉ này.");


        // ============================================================
        // 6. CHECK ITEM DELIVERY STATUS
        // ============================================================

        var orderWarehouseShipments =
            await _orderWarehouseShipments.GetByOrderIdAsync(
                order.Id);

        var isItemDelivered = orderWarehouseShipments
            .SelectMany(x => x.Parcels)
            .Any(x =>
                x.OrderItemId == orderItem.Id &&
                x.ParcelStatus == ParcelStatus.Delivered);

        if (!isItemDelivered)
            throw new BadRequestException(
                "Mặt hàng hiện tại chưa được giao tới bạn, " +
                "bạn không thể yêu cầu trả hàng.");


        // ============================================================
        // 7. VALIDATE QUANTITY
        // ============================================================

        if (request.Quantity <= 0)
            throw new BadRequestException(
                "Số lượng trả hàng phải lớn hơn 0.");

        if (request.Quantity > orderItem.Quantity)
            throw new BadRequestException(
                "Số lượng trả hàng không được lớn hơn số lượng đã mua.");


        // ============================================================
        // 8. CHECK EXISTING AFTER-SALES QUANTITY
        // ============================================================

        var totalAfterSalesQuantity =
            await _afterSalesRepository
                .GetTotalAfterSalesQuantityByOrderItemIdAsync(
                    orderItem.Id,
                    cancellationToken);

        var remainingQuantity =
            orderItem.Quantity - totalAfterSalesQuantity;

        if (request.Quantity > remainingQuantity)
        {
            throw new BadRequestException(
                $"Chỉ còn {remainingQuantity} sản phẩm có thể yêu cầu trả hàng.");
        }


        // ============================================================
        // 9. CREATE PICKUP ADDRESS SNAPSHOT
        // ============================================================

        var pickupAddressSnapshot = new AfterSaleAddressSnapshot
        {
            LogisticAddressType = LogisticAddressType.Pickup,

            ReceiverName = pickupAddress.ReceiverName,
            PhoneNumber = pickupAddress.PhoneNumber,

            CountryName = pickupAddress.CountryName,
            StateProvince = pickupAddress.StateProvince,
            City = pickupAddress.City,
            PostalCode = pickupAddress.PostalCode,

            ProvinceName = pickupAddress.ProvinceName,
            WardName = pickupAddress.WardName,
            AddressDetail = pickupAddress.AddressDetail,

            Latitude = pickupAddress.Latitude,
            Longitude = pickupAddress.Longitude
        };


        // ============================================================
        // 10. CREATE AFTER-SALES
        // ============================================================

        var returnRequest = new AfterSales
        {
            UserId = userId,

            OrderId = order.Id,

            AfterSaleType = AfterSaleType.Return,

            ReturnReason = request.Reason,

            Note = request.Note,

            RequestedAt = DateTime.UtcNow,

            Item = new AfterSalesItem
            {
                OrderItemId = orderItem.Id,

                ProductVariantId = orderItem.ProductVariantId,

                ReturnQuantity = request.Quantity
            },

            AfterSalePickUpAddressSnapshot =
                pickupAddressSnapshot
        };


        // ============================================================
        // 11. SAVE AFTER-SALES
        // ============================================================

        await _afterSalesRepository.AddAsync(
            returnRequest,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(
            cancellationToken);


        // ============================================================
        // 12. UPLOAD IMAGES
        // ============================================================

        if (request.ImageFiles is { Count: > 0 })
        {
            await _imageService.UploadAfterSaleImagesAsync(
                returnRequest.Id,
                request.ImageFiles,
                "AfterSaleImages");
        }


        // ============================================================
        // 13. RETURN DETAIL DTO
        // ============================================================

        return new AfterSaleDetailDto
        {
            AfterSaleId = returnRequest.Id,

            OrderId = returnRequest.OrderId,

            AfterSaleType = returnRequest.AfterSaleType,

            ReturnReason = returnRequest.ReturnReason,

            ExchangeReason = returnRequest.ExchangeReason,

            RequestedAt = returnRequest.RequestedAt,

            InspectedAt = returnRequest.InspectedAt,

            Note = returnRequest.Note,

            AfterSaleItems =
                new AfterSaleItemDto
                {
                    OrderItemId = returnRequest.Item.OrderItemId,

                    ProductVariantId =
                        returnRequest.Item.ProductVariantId,

                    ReturnQuantity =
                        returnRequest.Item.ReturnQuantity
                },


            AfterSaleExchangeItems = null,

            PickUpAddress = new AfterSaleAddressSnapshotDto
            {
                ReceiverName =
                    pickupAddressSnapshot.ReceiverName,

                PhoneNumber =
                    pickupAddressSnapshot.PhoneNumber,

                CountryName =
                    pickupAddressSnapshot.CountryName,

                StateProvince =
                    pickupAddressSnapshot.StateProvince,

                City =
                    pickupAddressSnapshot.City,

                PostalCode =
                    pickupAddressSnapshot.PostalCode,

                ProvinceName =
                    pickupAddressSnapshot.ProvinceName,

                WardName =
                    pickupAddressSnapshot.WardName,

                AddressDetail =
                    pickupAddressSnapshot.AddressDetail,

                Latitude =
                    pickupAddressSnapshot.Latitude,

                Longitude =
                    pickupAddressSnapshot.Longitude
            },

            DeliveryAddress = null
        };
    }

    // ============================================================
    // CREATE EXCHANGE REQUEST
    // Customer
    // ============================================================

    public async Task<AfterSaleDetailDto> CreateExchangeRequestAsync(
      ExchangeRequestModel request,
      CancellationToken cancellationToken)
    {
        // ============================================================
        // 1. GET CURRENT USER
        // ============================================================

        var userId = _currentUserService.GetUserId();


        // ============================================================
        // 2. VALIDATE REQUEST
        // ============================================================

        if (request.ProductExchangeFrom == null)
            throw new BadRequestException(
                "Product exchange from is required.");

        if (request.ProductExchangeTo == null)
            throw new BadRequestException(
                "Product exchange to is required.");

        if (request.ProductExchangeFrom.Quantity <= 0)
            throw new BadRequestException(
                "Exchange quantity must be greater than zero.");

        if (request.ProductExchangeTo.Quantity <= 0)
            throw new BadRequestException(
                "Replacement quantity must be greater than zero.");


        // ============================================================
        // 3. GET ORDER
        // ============================================================

        var order = await _orderRepository.GetByIdAsync(
            request.ProductExchangeFrom.OrderId,
            cancellationToken);

        if (order == null)
            throw new NotFoundException(
                "Order not found.");


        // ============================================================
        // 4. CHECK ORDER OWNERSHIP
        // ============================================================

        if (order.UserId != userId)
            throw new ForbiddenException(
                "You are not allowed to create an exchange request for this order.");


        // ============================================================
        // 5. GET PICKUP ADDRESS
        // ============================================================

        var pickupAddress = await _userAddressRepository.GetByIdAsync(
            request.PickUpAddressId,
            cancellationToken);

        if (pickupAddress == null)
            throw new NotFoundException(
                "Không tìm thấy địa chỉ lấy hàng.");


        // ============================================================
        // 6. CHECK PICKUP ADDRESS OWNERSHIP
        // ============================================================

        if (pickupAddress.UserId != userId)
            throw new ForbiddenException(
                "Bạn không có quyền sử dụng địa chỉ lấy hàng này.");


        // ============================================================
        // 7. GET DELIVERY ADDRESS
        // ============================================================

        var deliveryAddress = await _userAddressRepository.GetByIdAsync(
            request.DeliveryAddressId,
            cancellationToken);

        if (deliveryAddress == null)
            throw new NotFoundException(
                "Không tìm thấy địa chỉ giao hàng.");


        // ============================================================
        // 8. CHECK DELIVERY ADDRESS OWNERSHIP
        // ============================================================

        if (deliveryAddress.UserId != userId)
            throw new ForbiddenException(
                "Bạn không có quyền sử dụng địa chỉ giao hàng này.");


        // ============================================================
        // 9. GET ORIGINAL ORDER ITEM
        // ============================================================

        var orderItem = await _orderItemRepository
            .GetByOrderIdAndProductVariantIdAsync(
                order.Id,
                request.ProductExchangeFrom.ProductVariantId,
                cancellationToken);

        if (orderItem == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm trong đơn hàng.");


        // ============================================================
        // 10. CHECK ITEM DELIVERY STATUS
        // ============================================================

        var orderWarehouseShipments =
            await _orderWarehouseShipments
                .GetByOrderIdAsync(order.Id);

        var isItemDelivered =
            orderWarehouseShipments
                .SelectMany(x => x.Parcels)
                .Any(x =>
                    x.OrderItemId == orderItem.Id &&
                    x.ParcelStatus == ParcelStatus.Delivered);

        if (!isItemDelivered)
        {
            throw new BadRequestException(
                "Mặt hàng hiện tại chưa được giao tới bạn, " +
                "bạn không thể yêu cầu đổi sản phẩm.");
        }


        // ============================================================
        // 11. VALIDATE ORIGINAL QUANTITY
        // ============================================================

        if (request.ProductExchangeFrom.Quantity >
            orderItem.Quantity)
        {
            throw new BadRequestException(
                "Số lượng sản phẩm yêu cầu đổi không được vượt quá " +
                "số lượng đã mua.");
        }


        // ============================================================
        // 12. CHECK EXISTING AFTER-SALES QUANTITY
        // ============================================================

        var exchangedQuantity =
            await _afterSalesRepository
                .GetAfterSaleQuantityAsync(
                    order.Id,
                    orderItem.Id,
                    cancellationToken);

        var remainingQuantity =
            orderItem.Quantity - exchangedQuantity;

        if (request.ProductExchangeFrom.Quantity >
            remainingQuantity)
        {
            throw new BadRequestException(
                $"Chỉ còn {remainingQuantity} sản phẩm có thể yêu cầu đổi.");
        }


        // ============================================================
        // 13. GET ORIGINAL PRODUCT VARIANT
        // ============================================================

        var originalProductVariant =
            await _productVariantRepository.GetByIdAsync(
                request.ProductExchangeFrom.ProductVariantId,
                cancellationToken);

        if (originalProductVariant == null)
            throw new NotFoundException(
                "Original product variant not found.");


        // ============================================================
        // 14. GET REPLACEMENT PRODUCT VARIANT
        // ============================================================

        var replacementProductVariant =
            await _productVariantRepository.GetByIdAsync(
                request.ProductExchangeTo.ProductVariantId,
                cancellationToken);

        if (replacementProductVariant == null)
            throw new NotFoundException(
                "Replacement product variant not found.");


        // ============================================================
        // 15. CREATE PICKUP ADDRESS SNAPSHOT
        // ============================================================

        var pickupAddressSnapshot = new AfterSaleAddressSnapshot
        {
            LogisticAddressType = LogisticAddressType.Pickup,

            ReceiverName = pickupAddress.ReceiverName,
            PhoneNumber = pickupAddress.PhoneNumber,

            CountryName = pickupAddress.CountryName,
            StateProvince = pickupAddress.StateProvince,
            City = pickupAddress.City,
            PostalCode = pickupAddress.PostalCode,

            ProvinceName = pickupAddress.ProvinceName,
            WardName = pickupAddress.WardName,
            AddressDetail = pickupAddress.AddressDetail,

            Latitude = pickupAddress.Latitude,
            Longitude = pickupAddress.Longitude
        };


        // ============================================================
        // 16. CREATE DELIVERY ADDRESS SNAPSHOT
        // ============================================================

        var deliveryAddressSnapshot = new AfterSaleAddressSnapshot
        {
            LogisticAddressType = LogisticAddressType.Delivery,

            ReceiverName = deliveryAddress.ReceiverName,
            PhoneNumber = deliveryAddress.PhoneNumber,

            CountryName = deliveryAddress.CountryName,
            StateProvince = deliveryAddress.StateProvince,
            City = deliveryAddress.City,
            PostalCode = deliveryAddress.PostalCode,

            ProvinceName = deliveryAddress.ProvinceName,
            WardName = deliveryAddress.WardName,
            AddressDetail = deliveryAddress.AddressDetail,

            Latitude = deliveryAddress.Latitude,
            Longitude = deliveryAddress.Longitude
        };


        // ============================================================
        // 17. CREATE AFTER SALES
        // ============================================================

        var afterSales = new AfterSales
        {
            UserId = userId,

            OrderId = order.Id,

            AfterSaleType = AfterSaleType.Exchange,

            ExchangeReason = request.Reason,

            Note = request.Note,

            RequestedAt = DateTime.UtcNow,

            Item = new AfterSalesItem
            {
                OrderItemId = orderItem.Id,

                ProductVariantId =
                    request.ProductExchangeFrom.ProductVariantId,

                ReturnQuantity =
                    request.ProductExchangeFrom.Quantity
            },

            ExchangeItems = new AfterSalesExchangeItem
            {
                ProductVariantId =
                    request.ProductExchangeTo.ProductVariantId,

                Quantity =
                    request.ProductExchangeTo.Quantity
            },

            AfterSalePickUpAddressSnapshot =
                pickupAddressSnapshot,

            AfterSaleDeliveryAddressSnapshot =
                deliveryAddressSnapshot
        };


        // ============================================================
        // 18. SAVE
        // ============================================================

        await _afterSalesRepository.AddAsync(
            afterSales,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(
            cancellationToken);


        // ============================================================
        // 19. UPLOAD IMAGES
        // ============================================================

        if (request.ImageFiles is { Count: > 0 })
        {
            await _imageService.UploadAfterSalesImagesAsync(
                afterSales.Id,
                request.ImageFiles,
                cancellationToken);
        }


        // ============================================================
        // 20. RETURN DETAIL DTO
        // ============================================================

        return new AfterSaleDetailDto
        {
            AfterSaleId = afterSales.Id,

            OrderId = afterSales.OrderId,

            AfterSaleType = afterSales.AfterSaleType,

            ReturnReason = afterSales.ReturnReason,

            ExchangeReason = afterSales.ExchangeReason,

            RequestedAt = afterSales.RequestedAt,

            InspectedAt = afterSales.InspectedAt,

            Note = afterSales.Note,

            AfterSaleItems =
                new AfterSaleItemDto
                {
                    OrderItemId = afterSales.Item.OrderItemId,

                    ProductVariantId =
                        afterSales.Item.ProductVariantId,

                    ReturnQuantity =
                        afterSales.Item.ReturnQuantity
                },


            AfterSaleExchangeItems =
                new AfterSaleExchangeItemDto
                {
                    ProductVariantId =
                        afterSales.ExchangeItems.ProductVariantId,

                    ExchangeQuantity =
                        afterSales.ExchangeItems.Quantity
                },


            PickUpAddress = new AfterSaleAddressSnapshotDto
            {
                ReceiverName =
                    pickupAddressSnapshot.ReceiverName,

                PhoneNumber =
                    pickupAddressSnapshot.PhoneNumber,

                CountryName =
                    pickupAddressSnapshot.CountryName,

                StateProvince =
                    pickupAddressSnapshot.StateProvince,

                City =
                    pickupAddressSnapshot.City,

                PostalCode =
                    pickupAddressSnapshot.PostalCode,

                ProvinceName =
                    pickupAddressSnapshot.ProvinceName,

                WardName =
                    pickupAddressSnapshot.WardName,

                AddressDetail =
                    pickupAddressSnapshot.AddressDetail,

                Latitude =
                    pickupAddressSnapshot.Latitude,

                Longitude =
                    pickupAddressSnapshot.Longitude
            },

            DeliveryAddress = new AfterSaleAddressSnapshotDto
            {
                ReceiverName =
                    deliveryAddressSnapshot.ReceiverName,

                PhoneNumber =
                    deliveryAddressSnapshot.PhoneNumber,

                CountryName =
                    deliveryAddressSnapshot.CountryName,

                StateProvince =
                    deliveryAddressSnapshot.StateProvince,

                City =
                    deliveryAddressSnapshot.City,

                PostalCode =
                    deliveryAddressSnapshot.PostalCode,

                ProvinceName =
                    deliveryAddressSnapshot.ProvinceName,

                WardName =
                    deliveryAddressSnapshot.WardName,

                AddressDetail =
                    deliveryAddressSnapshot.AddressDetail,

                Latitude =
                    deliveryAddressSnapshot.Latitude,

                Longitude =
                    deliveryAddressSnapshot.Longitude
            }
        };
    }

    // ============================================================
    // CANCEL RETURN / EXCHANGE REQUEST
    // Customer
    // ============================================================

    public async Task CancelAfterSalesRequestAsync(
     int afterSalesId,
     CancellationToken cancellationToken)
    {
        var afterSale = await _afterSalesRepository
            .GetByIdAsync(afterSalesId, cancellationToken);

        if (afterSale == null)
            throw new NotFoundException(
                "Không tìm thấy thông tin yêu cầu.");

        var userId = _CurrentUserService.UserId;

        if (afterSale.UserId != userId)
            throw new BadRequestException(
                "Yêu cầu After-Sales này không phải của bạn.");

        if (afterSale.AfterSaleRequestStatus != AfterSaleRequestStatus.Pending)
            throw new BadRequestException(
                "Chỉ có thể hủy yêu cầu khi yêu cầu đang chờ admin xử lý.");

        afterSale.AfterSaleRequestStatus =
            AfterSaleRequestStatus.Cancelled;

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    // ============================================================
    // APPROVE RETURN / EXCHANGE REQUEST
    // Admin
    // ============================================================

    public async Task<AfterSaleDetailDto> ApproveAfterSalesRequestAsync(
      int afterSalesId,
      CancellationToken cancellationToken)
    {
        var afterSale = await _afterSalesRepository
            .GetByIdAsync(
                afterSalesId,
                cancellationToken);

        if (afterSale == null)
            throw new NotFoundException(
                "Không tìm thấy yêu cầu After-Sales.");

        if (afterSale.AfterSaleRequestStatus !=
            AfterSaleRequestStatus.Pending)
        {
            throw new BadRequestException(
                "Yêu cầu hiện tại không ở trạng thái có thể được chấp nhận.");
        }

        afterSale.AfterSaleRequestStatus =
            AfterSaleRequestStatus.Approved;


        await _unitOfWork.SaveChangesAsync(
            cancellationToken);

        return MapToAfterSaleDetailDto(afterSale);
    }

    // ============================================================
    // REJECT RETURN / EXCHANGE REQUEST
    // Admin
    // ============================================================

    public async Task<AfterSaleDetailDto> RejectAfterSalesRequestAsync(
    int afterSalesId,
    CancellationToken cancellationToken)
    {
        var afterSale = await _afterSalesRepository
            .GetByIdAsync(
                afterSalesId,
                cancellationToken);

        if (afterSale == null)
            throw new NotFoundException(
                "Không tìm thấy yêu cầu After-Sales.");

        if (afterSale.AfterSaleRequestStatus !=
            AfterSaleRequestStatus.Pending)
        {
            throw new BadRequestException(
                "Yêu cầu hiện tại không ở trạng thái có thể bị từ chối.");
        }

        afterSale.AfterSaleRequestStatus =
            AfterSaleRequestStatus.Declined;

        await _unitOfWork.SaveChangesAsync(
            cancellationToken);

        return MapToAfterSaleDetailDto(afterSale);
    }

    //api nút calculate pickup
    public async Task<LogisticReturnData> CalculatePickUpLogistics(int afterSalesId)
    {
        var afterSale = await _afterSalesRepository.GetByIdAsync(afterSalesId);
        if (afterSale == null) throw new NotFoundException("Không tìm thấy thông tin request");
        if (afterSale.AfterSaleRequestStatus != AfterSaleRequestStatus.Approved) throw new BadRequestException("request phải được approve trước khi tiến hành tính toán logistic.");
        //trả về model productSpecdto gì đó...
        var productReturnSpec = await _packagingService.GetPackagingSpecByIdAndQuantityAsync(afterSale.Item.productVariantId, afterSale.Item.Quantity);

        var pickUpAddress = afterSale.AfterSalePickUpAddressSnapshot;
        var warehouseSelectionRequest = new WarehouseSelectionRequest
        {
            Lattitude = pickUpAddress.Lattitude,
            Longtitude = pickUpAddress.Longtitude
        };

        var warehouseDistances = await _warehouseService.FindNearestWarehousesAsync(warehouseSelectionRequest);

        var optedWarehouse = FindWarehouseSatisfiedForAfterSaleShipment(warehouseDistances, afterSale);
        afterSale.OptedWarehouseId = optedWarehouse.WarehouseId;
        afterSale.Warehouse = optedWarehouse;
        //optedWarehouse sẽ có kiểu {int returnWarehouseId, List<int> exchangeWarehouseIds}
        var warehouse = await _warehouseRepository.GetByIdAsync(optedWarehouse.WarehouseId);
        var orderItemAvalable = new OrderItemAvailable
        {
            productVariantId = afterSale.Item.ProductVariantId,
            Quantity = afterSale.Item.Quantity,

        };
        var parcels = await _parcelEstimationService.EstimateAsync(orderItemAvalable);
        var parcelSpecDtos = parcels.Select(x => x.Parcels.Select(x => x.ParcelSpecDto));
        var userAddress = _mapper.Map<UserAddress>(pickUpAddress);

        var optimizedRates = _shipingAllocationService.GetAndRecalculateLatestShippingRates(userAddress, warehouse, parcelSpecDtos);
        var returnShipment = await CreateReturnShipment(afterSale, parcels);
        var afterSaleShipment = new AfterSaleShipment
        {
            AfterSale = afterSale,
            OrderWarehouseShipment = returnShipment
        };
        await _afterSaleShipmentRepository.AddAsync(afterSaleShipment);
        await _redisService.SetAsync(
         RedisKeys.logisticReturnShipmentData(afterSale.Id),
         optimizedRates,
         TimeSpan.FromMinutes(30));

        return new LogisticReturnData
        {
            Warehouse = warehouse,
            UserAddress = userAddress,
            AvailableRates = optimizedRates,
            Item = afterSale.Item
        };
    }

    private async Task<OrderWarehouseShipment> CreateReturnShipment(AfterSales afterSale, List<Parcel> parcels)
    {
        var orderWarehouse = await _orderWarehouseRepository.GetByOrderIdAndWarehouseId(afterSale.OrderId, afterSale.OptedWarehouseId);
        var returnShipment = new OrderWarehouseShipment
        {
            ShipmentNumber = orderWarehouse?.Shipments.Count != 0 ? orderWarehouse?.Shipments.Count + 1 : 1,
            ShippingType = ShippingType.ReturnShipment,
            Status = OrderWarehouseShipmentStatus.Returned,
            Parcels = parcels,
        };

        if (!orderWarehouse)
        {
            var newOrderWarehouse = new OrderWarehouse
            {
                OrderId = afterSale.OrderId,
                WarehouseId = afterSale.OptedWarehouseId,
                ShipmentCount = 1,
                ParcelCount = parcels.Count(),
                CreatedAt = DateTime.UtcNow,
                CompletedAt = null,
                Items = new List<OrderWarehouseItem>()
                {
                    new OrderWarehouseItem
                    {
                        OrderItemId = afterSale.Item.OrderItemId,
                        ProductVariantId = afterSale.Item.ProductVariantId,
                        Quantity = afterSale.Item.ReturnQuantity
                    }
                },
                Shipments = [returnShipment],
                //còn data nữa mà tính sau, hiện gán các data quan trọng th
            };
            await _orderWarehouseRepository.AddAsync(newOrderWarehouse);

        }
        else
        {
            orderWarehouse.Shipments.Add(returnShipment);
        }

        await _unitOfWork.SaveChangesAsync();

        return returnShipment;
    }

    public async Task<AfterSaleManagementData> GetAfterSaleManagementDataAsync(int afterSaleId, CancellationToken token)
    {

        var afterSale = await _afterSalesRepository.GetByIdAsync(afterSaleId);
        if (afterSale == null) throw new NotFoundException("Không tìm thấy aftersale.");
        var logisticReturnData = await GetLogisticReturnShipmentData(afterSaleId, token);
        var deliveryData = await GetDeliveryShipmentData(afterSaleId);

        return new AfterSaleManagementData
        {
            ReturnData = logisticReturnData,
            DeliveryData = deliveryData,
            Status = afterSale.InspectionStatus
        };

    }

    //approve/reject cho cả return và exchange, vì return/exchange đều có điều kiện cho phép return/exchange sau khi inspection
    //approve api
    public async Task<InspectionResultDto> ApproveInspection(
      int afterSaleId,
      string? note)
    {
        var afterSale = await _afterSalesRepository.GetByIdAsync(afterSaleId);

        if (afterSale == null)
            throw new NotFoundException("Không tìm thấy afterSale");

        if (afterSale.InspectionStatus != InspectionStatus.Pending)
            throw new BadRequestException("Inspection đã được xử lý trước đó.");

        afterSale.InspectionStatus = InspectionStatus.Approved;
        afterSale.InspectionReason = InspectionReason.None;
        afterSale.InspectedAt = DateTime.UtcNow;
        afterSale.InspectionNote = note;

        await _unitOfWork.SaveChangesAsync();

        return new InspectionResultDto
        {
            Status = afterSale.InspectionStatus,
            Reason = afterSale.InspectionReason,
            Note = afterSale.InspectionNote,
            InspectedAt = afterSale.InspectedAt
        };
    }


    //reject api
    public async Task<InspectionResultDto> RejectInspection(
    int afterSaleId,
    string? note,
    InspectionReason reason)
    {
        var afterSale = await _afterSalesRepository.GetByIdAsync(afterSaleId);
        var orderWarehouse = await _orderWarehouseRepsitory.getByOrderIdAndWarehouseId(afterSale.OrderId, afterSale.WarehouseId);
        if (orderWarehouse == null) throw new NotFoundException("Không tìm thấy orderWarehouse.");

        if (afterSale == null)
            throw new NotFoundException("Không tìm thấy afterSale");

        if (afterSale.InspectionStatus != InspectionStatus.Pending)
            throw new BadRequestException("Inspection đã được xử lý trước đó.");

        if (!InspectionValidator.IsRejectedReason(reason))
            throw new BadRequestException(
                "Lý do từ chối inspection không hợp lệ.");

        afterSale.InspectionStatus = InspectionStatus.Rejected;
        afterSale.InspectionReason = reason;
        afterSale.InspectedAt = DateTime.UtcNow;
        afterSale.InspectionNote = note;


        var deliveryBackShipment = new OrderWarehouseShipment
        {
            OrderWarehouseId = orderWarehouse.OrderWarehouseId,
            ShipmentNumber = orderWarehouse.Shipments.Count() + 1,
            ShippingType = ShippingType.DeliveryShipment,
            LabelPurchaseStatus = LabelPurchaseStatus.NotPurchased,
            CreatedAt = DateTime.UtcNow,
        };
        await _OrderWarehouseShipmentRepository.AddAsync(deliveryBackShipment);

        await _unitOfWork.SaveChangesAsync();

        return new InspectionResultDto
        {
            Status = afterSale.InspectionStatus,
            Reason = afterSale.InspectionReason,
            Note = afterSale.InspectionNote,
            InspectedAt = afterSale.InspectedAt
        };
    }

    //inspection reject: yêu cầu user thanh toán ship để nhận lại hàng
    // Inspection Reject:
// User phải thanh toán phí vận chuyển để nhận hàng về
public async Task<ShipmentPaymentData> ShipmentPaymentInfoForUser(
    int aftersaleId)
{
    var aftersale =
        await _afterSalesRepository.GetByIdAsync(aftersaleId);

    if (aftersale == null)
        throw new NotFoundException(
            "Khong tim thay thong tin afterSale");

    if (aftersale.InspectionStatus != InspectionStatus.Rejected)
        throw new BadRequestException(
            "Inspection phải reject mới bắt user trả tiền ship");

    // Shipment chiều về: Warehouse -> Customer
    var shipment =
        await _afterSaleShipmentRepository
            .getReturnShipmentByAfterSaleId(aftersaleId);

    if (shipment == null)
        throw new NotFoundException(
            "Khong tim thay shipment de gui hang ve cho customer");

    var cacheKey =
        RedisKeys.logisticDeliveryShipmentDataForUser(aftersaleId);

    var shipmentPaymentCache =
        await _redisService.GetAsync<ShippingRateResponse>(cacheKey);

    // Có cache -> không cần Get Rates lại
    if (shipmentPaymentCache != null)
    {
        return new ShipmentPaymentData
        {
            ShipmentReturnRate = aftersale.ReturnShipmentRate,
            DeliveryRates = shipmentPaymentCache.Rates
        };
    }

    // ==========================================
    // BUILD PARCEL SPECS
    // ==========================================

    var parcelSpecDtos = shipment.Parcels
        .Select(x => new ParcelSpecDto
        {
            TotalWeight = x.ParcelWeight,
            Height = x.ParcelHeight,
            Width = x.ParcelWidth,
            Length = x.ParcelLength
        })
        .ToList();

    // ==========================================
    // DELIVERY ADDRESS
    // Warehouse -> Customer
    // ==========================================

    var userAddress =
        _mapper.Map<UserAddress>(
            aftersale.AfterSaleDeliveryAddressSnapshot);

    // ==========================================
    // GET LATEST RATES
    // ==========================================

    var shippingRateResponse =
        await _shippingAllocationService
            .GetAndRecalculateLatestShippingRates(
                userAddress,
                aftersale.Warehouse,
                parcelSpecDtos);

    if (shippingRateResponse == null ||
        shippingRateResponse.Rates == null ||
        shippingRateResponse.Rates.Count == 0)
    {
        throw new BadRequestException(
            "Khong tim thay phuong thuc van chuyen phu hop");
    }

    // ==========================================
    // CACHE RATES
    // ==========================================

    await _redisService.SetAsync(
        cacheKey,
        shippingRateResponse,
        TimeSpan.FromMinutes(30));

    // ==========================================
    // RESPONSE
    // ==========================================

    return new ShipmentPaymentData
    {
        // Chiều đi:
        // Customer -> Warehouse
        ShipmentReturnRate = aftersale.ReturnShipmentRate,

        // Chiều về:
        // Warehouse -> Customer
        DeliveryRates = shippingRateResponse.Rates
    };
}

    //thanh toán phí ship 2 chiều để nhận lại hàng(inspection reject)
    public async Task PayForBothShipment(string rateId)
    {
        //user ấn nút pay thì sẽ pay toàn bộ tiền
        //user pay thành công -> cập nhật afterSale pay nhận lại hàng thàng công
        //-> admin kho thấy và kiểm tra lại hàng rồi đưa carrier trả về chủ cũ.
        // nếu ko pay thì afterSale status là unclaimed
    }

    //refund, sau khi inspection approve cho return request (api)
    public async Task RefundToUser(int afterSaleId)
    {
        var aftersale = await _afterSalesRepository.GetByIdAsync(afterSaleId);
        if (aftersale == null) throw new NotFoundException("Khong tim thay thong tin afterSale");
        if (aftersale.InspectionStatus != InspectionStatus.Approved) throw new BadRequestException("trạng thái inspect ko được chấp thuận nên ko đc refund");
        if (aftersale.AfterSaleType != AfterSaleType.Return) throw new BadRequestException("cần phải là return request để có thể refund. nếu là exchange request, thì phải process theo exchange");
        //... kiểm tra tài khoản user đã có chưa,chưa có thì throw, gọi provider payment...
    }

    // xử lý gap giữa các price
    public async Task ProcessPriceGap(int afterSaleId)
    {
        var aftersale = await _afterSalesRepository.GetByIdAsync(afterSaleId);
        if (aftersale == null) throw new NotFoundException("Khong tim thay thong tin afterSale");
        if (aftersale.InspectionStatus != InspectionStatus.Approved) throw new BadRequestException("trạng thái inspect ko được chấp thuận nên ko đc tiến hành exchange");
        if (aftersale.AfterSaleType != AfterSaleType.Exchange) throw new BadRequestException("cần phải là Exchange request để có thể tiến hành");
        var returnItem = aftersale.Item;
        var exchangeItem = aftersale.ExchangeItem;
        var priceGap = (returnItem.ProductVariants.price * returnItem.Quantity) - (exchangeItem.ProductVariants.Price * exchangeItem.Quantity);
        if (priceGap < 0) requestMorePayment(aftersale);
        if (priceGap > 0) requestRefundGap(aftersale);
        else if (priceGap == 0)
        {
            aftersale.IsPriceGapProcessed = true;
        }
    }

    //xử lý exchange, tạo shipment ở các warehouse, bên đó nhận và mở trang quản lý shipment ra và getrate/buy label/add 2 bảng provider 
    public async Task<LogisticDeliveryData> ProcessedExchange(
        int afterSaleId,
        CancellationToken token)
    {
        // =========================================================
        // 1. LOAD AFTER SALE
        // =========================================================

        var aftersale =
            await _afterSalesRepository.GetByIdAsync(afterSaleId);

        if (aftersale == null)
            throw new NotFoundException(
                "Khong tim thay thong tin afterSale");

        if (aftersale.InspectionStatus != InspectionStatus.Approved)
            throw new BadRequestException(
                "Trang thai inspect khong duoc chap thuan nen khong duoc tien hanh exchange");

        if (aftersale.AfterSaleType != AfterSaleType.Exchange)
            throw new BadRequestException(
                "Can phai la Exchange request de co the tien hanh");

        if (!aftersale.IsPriceGapProcessed)
            throw new BadRequestException(
                "Can xu ly price gap truoc khi tien hanh exchange");

        if (aftersale.ExchangeItem == null)
            throw new BadRequestException(
                "Khong tim thay ExchangeItem");

        if (aftersale.AfterSaleDeliveryAddressSnapshot == null)
            throw new BadRequestException(
                "Khong tim thay dia chi giao hang exchange");


        // =========================================================
        // 2. BUILD EXCHANGE ITEM
        // =========================================================

        var orderItem = new OrderItemDto
        {
            ProductVariantId =
                aftersale.ExchangeItem.ProductVariantId,

            Quantity =
                aftersale.ExchangeItem.Quantity
        };

        var deliveryAddress =
            _mapper.Map<UserAddress>(
                aftersale.AfterSaleDeliveryAddressSnapshot);


        // =========================================================
        // 3. ALLOCATION
        // =========================================================

        var allocationResults =
            await _shippingAllocationService.AllocatingWarehouses(
                [orderItem],
                deliveryAddress);

        if (allocationResults == null ||
            allocationResults.Count == 0)
        {
            throw new NotFoundException(
                "Khong tim thay phuong an allocation phu hop");
        }


        // =========================================================
        // 4. CHOOSE ALLOCATION SOLUTION
        // =========================================================

        var selectedSolution =
            allocationResults.FirstOrDefault();

        if (selectedSolution == null ||
            selectedSolution.Count == 0)
        {
            throw new NotFoundException(
                "Khong tim thay fulfillment shipment");
        }


        // =========================================================
        // 5. GET WAREHOUSE IDS
        // =========================================================

        var warehouseIds =
            selectedSolution
                .SelectMany(x => x.FulfillmentParcels)
                .Select(x => x.Warehouse.WarehouseId)
                .Distinct()
                .ToList();

        if (warehouseIds.Count == 0)
            throw new NotFoundException(
                "Khong tim thay warehouse sau khi allocation");


        // =========================================================
        // 6. LOAD EXISTING ORDER WAREHOUSE
        // =========================================================

        var existingOrderWarehouses =
            await _orderWarehouse
                .GetByOrderIdAndWarehouseIds(
                    aftersale.OrderId,
                    warehouseIds);

        var orderWarehouseMap =
            existingOrderWarehouses
                .ToDictionary(x => x.WarehouseId);


        // =========================================================
        // 7. BUILD GRAPH
        // =========================================================

        foreach (var fulfillmentShipment in selectedSolution)
        {
            token.ThrowIfCancellationRequested();

            foreach (var fulfillmentParcel
                     in fulfillmentShipment.FulfillmentParcels)
            {
                token.ThrowIfCancellationRequested();

                var warehouseId =
                    fulfillmentParcel.Warehouse.WarehouseId;


                // =================================================
                // 7.1 GET EXISTING ORDER WAREHOUSE
                //     OR CREATE NEW ONE
                // =================================================

                if (!orderWarehouseMap.TryGetValue(
                        warehouseId,
                        out var orderWarehouse))
                {
                    orderWarehouse = new OrderWarehouse
                    {
                        OrderId =
                            aftersale.OrderId,

                        WarehouseId =
                            warehouseId,

                        // Các field khác của OrderWarehouse
                        // Status = ...
                        // CreatedAt = DateTime.UtcNow,
                        // ...
                    };

                    await _orderWarehouse.AddAsync(
                        orderWarehouse);

                    orderWarehouseMap.Add(
                        warehouseId,
                        orderWarehouse);
                }


                // =================================================
                // 7.2 CREATE SHIPMENT
                // =================================================

                var shipment =
                    new OrderWarehouseShipment
                    {
                        OrderWarehouse =
                            orderWarehouse,

                        AfterSaleId =
                            aftersale.Id,

                        Purpose =
                            ShipmentPurpose.Exchange,

                        // Các field khác
                        // Status = ...
                        // ShipmentPackingStatus = ...
                        // ...
                    };


                // =================================================
                // 7.3 CREATE PARCELS
                // =================================================

                foreach (var fulfillmentParcelItem
                         in fulfillmentShipment.Parcels)
                {
                    token.ThrowIfCancellationRequested();

                    var parcelSpec =
                        fulfillmentParcelItem.ParcelSpecDto;

                    var parcel =
                        new Parcel
                        {
                            OrderWarehouseShipment =
                                shipment,

                            Classification =
                                fulfillmentParcelItem.Classification,

                            TotalWeight =
                                parcelSpec.TotalWeight,

                            Height =
                                parcelSpec.Height,

                            Width =
                                parcelSpec.Width,

                            Length =
                                parcelSpec.Length,

                            // Status = ParcelStatus.Packing
                        };


                    // =============================================
                    // 7.4 CREATE PARCEL ITEMS
                    // =============================================

                    foreach (var fulfillmentItem
                             in fulfillmentParcelItem.Items)
                    {
                        var parcelItem =
                            new ParcelItem
                            {
                                Parcel =
                                    parcel,

                                ProductVariantId =
                                    fulfillmentItem.ProductVariantId,

                                Quantity =
                                    fulfillmentItem.Quantity
                            };

                        parcel.Items.Add(parcelItem);
                    }


                    // Add Parcel vào Shipment
                    shipment.Parcels.Add(parcel);
                }


                // =================================================
                // 7.5 ADD SHIPMENT TO ORDER WAREHOUSE
                // =================================================

                orderWarehouse.Shipments.Add(shipment);
            }
        }


        // =========================================================
        // 8. SAVE ENTIRE GRAPH
        // =========================================================

        await _unitOfWork.SaveChangesAsync();


        // =========================================================
        // 9. RETURN LOGISTIC DATA
        // =========================================================

        var responseWarehouses =
            selectedSolution
                .SelectMany(x => x.FulfillmentParcels)
                .Select(x => x.Warehouse)
                .GroupBy(x => x.WarehouseId)
                .Select(x => new AfterSaleWarehouseDtoResponse
                {
                    WarehouseId = x.Key,

                    WarehouseName =
                        x.First().WarehouseName
                })
                .ToList();


        return new LogisticDeliveryData
        {
            Warehouses =
                responseWarehouses,

            UserAddress =
                _mapper.Map<UserAddress>(
                    aftersale.AfterSaleDeliveryAddressSnapshot),

            LabelUrl = null,

            PurchasedRate = null,

            Item = new DeliveryItem
            {
                ProductVariantId =
                    aftersale.ExchangeItem.ProductVariantId,

                DeliveryQuantity =
                    aftersale.ExchangeItem.Quantity
            }
        };
    }

    public async Task<LogisticReturnData> GetLogisticReturnShipmentData(int afterSaleId, CancellationToken token)
    {
        var aftersale = await _afterSalesRepository.GetByIdAsync(afterSaleId);
        if (aftersale == null) throw new NotFoundException("Khong tim thay thong tin afterSale");
        var avaialabelRates = await _redisService.GetAsync(RedisKeys.logisticReturnShipmentData(afterSaleId));
        var userAddress = _mapper.Map<UserAddress>(afterSale.User);
        var orderWarehouseShipment = await _afterSaleShipmentRepository.GetByAfterSaleIdAsync(afterSaleId);
        // tạo model chứa boughtRate và các thông tin của nó
        return new LogisticReturnData
        {
            Warehouse = aftersale.Warehouse,
            UserAddress = aftersale.User,
            AvailableRates = avaialabelRates,
            //thêm thông tin boughtRate ...
            Item = aftersale.Item
        };

    }

    //buy label

    public async Task<LogisticReturnData> BuyLabelForReturnShipment(
        int afterSaleId,
        string rateId,
        CancellationToken token)
    {
        // =========================================================
        // 1. Get AfterSale
        // =========================================================

        var afterSale = await _afterSalesRepository
            .GetByIdAsync(afterSaleId, token);


        if (afterSale == null)
            throw new KeyNotFoundException(
                $"AfterSale with id {afterSaleId} not found.");

        if (!afterSale.OptedWarehouseId.HasValue)
            throw new InvalidOperationException(
                "Return shipment does not have an opted warehouse.");

        // =========================================================
        // 2. Get Return Shipment
        // =========================================================

        var returnShipment = await _orderWarehouseShipmentRepository
            .GetReturnShipmentByAfterSaleAsync(
                afterSaleId,
                afterSale.OptedWarehouseId.Value,
                token);

        if (returnShipment == null)
            throw new KeyNotFoundException(
                "Return shipment not found.");

        if (returnShipment.ShippingType != ShippingType.ReturnShipment)
            throw new InvalidOperationException(
                "The shipment is not a return shipment.");

        if (returnShipment.Parcels == null ||
            returnShipment.Parcels.Count == 0)
        {
            throw new InvalidOperationException(
                "Return shipment does not contain any parcels.");
        }

        // =========================================================
        // 3. Get cached rate response
        // =========================================================

        var rateResponse = await _redisService.GetAsync<ShippingRateResponse>(
            RedisKeys.logisticReturnShipmentData(afterSaleId));

        if (rateResponse == null)
            throw new InvalidOperationException(
                "Shipping rate data has expired or does not exist. " +
                "Please calculate shipping rates again.");

        // =========================================================
        // 4. Find selected aggregate rate
        // =========================================================

        var selectedRate = rateResponse.Rates
            .FirstOrDefault(x => x.RateId == rateId);

        if (selectedRate == null)
            throw new InvalidOperationException(
                $"Shipping rate '{rateId}' was not found.");
        afterSale.ReturnShipmentRate = selectedRate.Rate;
        // =========================================================
        // 5. Validate rate shipment mappings
        // =========================================================

        if (rateResponse.Shipments == null ||
            rateResponse.Shipments.Count == 0)
        {
            throw new InvalidOperationException(
                "Shipping rate response does not contain shipment mappings.");
        }

        if (rateResponse.Shipments.Count != returnShipment.Parcels.Count)
        {
            throw new InvalidOperationException(
                "The number of shipping provider shipments does not match " +
                "the number of return parcels.");
        }

        foreach (var rateShipment in rateResponse.Shipments)
        {
            var parcel = returnShipment.Parcels
                .FirstOrDefault(x => x.Id == rateShipment.ParcelId);

            if (parcel == null)
            {
                throw new InvalidOperationException(
                    $"Parcel '{rateShipment.ParcelId}' from rate response " +
                    "does not belong to this return shipment.");
            }

            if (string.IsNullOrWhiteSpace(rateShipment.ShipmentId))
            {
                throw new InvalidOperationException(
                    $"External shipment ID is missing for parcel " +
                    $"'{rateShipment.ParcelId}'.");
            }
        }

        // =========================================================
        // 6. Build BuyLabelRequest
        // =========================================================

        var buyLabelRequest = new BuyLabelRequest
        {
            OrderWarehouseShipmentId = returnShipment.Id,

            // Important:
            // This is the EasyPost Order ID when this is multiparcel.
            ExternalOrderId = rateResponse.ExternalOrderId,

            Parcels = rateResponse.Shipments
                .Select(rateShipment =>
                {
                    var parcel = returnShipment.Parcels
                        .First(x => x.Id == rateShipment.ParcelId);

                    return new ParcelBuyLabelRequest
                    {
                        ParcelId = parcel.Id,

                        // EasyPost Shipment ID
                        ExternalShipmentId = rateShipment.ShipmentId,

                        // For multiparcel this may represent the selected
                        // aggregate rate, but the provider should NOT use
                        // this as an individual Shipment.Buy rate.
                        ExternalRateId = rateId,

                        RequestBody = new LabelBuyRequestBody
                        {
                            Carrier = selectedRate.Carrier,
                            Service = selectedRate.Service
                        }
                    };
                })
                .ToList()
        };

        // =========================================================
        // 7. Buy Label ONCE
        // =========================================================

        var labelResult = await _shippingCalculation.BuyLabelAsync(
            buyLabelRequest,
            token);

        if (labelResult == null)
            throw new InvalidOperationException(
                "Shipping provider returned an empty Buy Label result.");

        if (labelResult.ExternalShipments == null ||
            labelResult.ExternalShipments.Count == 0)
        {
            throw new InvalidOperationException(
                "Shipping provider did not return any purchased shipments.");
        }

        // =========================================================
        // 8. Validate returned shipments
        // =========================================================

        if (labelResult.ExternalShipments.Count !=
            returnShipment.Parcels.Count)
        {
            throw new InvalidOperationException(
                "The number of purchased shipments returned by the provider " +
                "does not match the number of return parcels.");
        }

        foreach (var externalShipment in labelResult.ExternalShipments)
        {
            if (string.IsNullOrWhiteSpace(
                    externalShipment.ExternalShipmentId))
            {
                throw new InvalidOperationException(
                    "Provider returned a shipment without an external shipment ID.");
            }

            var rateShipment = rateResponse.Shipments
                .FirstOrDefault(x =>
                    x.ShipmentId ==
                    externalShipment.ExternalShipmentId);

            if (rateShipment == null)
            {
                throw new InvalidOperationException(
                    $"Purchased external shipment " +
                    $"'{externalShipment.ExternalShipmentId}' " +
                    "was not found in the original rate response.");
            }

            var parcel = returnShipment.Parcels
                .FirstOrDefault(x => x.Id == rateShipment.ParcelId);

            if (parcel == null)
            {
                throw new InvalidOperationException(
                    $"Could not map external shipment " +
                    $"'{externalShipment.ExternalShipmentId}' " +
                    "to a return parcel.");
            }
        }

        // =========================================================
        // 9. CREATE OrderWarehouseShipmentProvider
        // =========================================================
        // At this point Buy Label has succeeded.
        //
        // Therefore we create the provider record for the first time.
        // No need to search for an existing provider record.

        var shipmentProvider = new OrderWarehouseShipmentProvider
        {
            OrderWarehouseShipment = returnShipment,

            Provider = "EasyPost",

            ExternalOrderId =
                labelResult.ExternalOrderId
                ?? rateResponse.ExternalOrderId
        };

        await _orderWarehouseShipmentProviderRepository
            .AddAsync(shipmentProvider, token);

        // =========================================================
        // 10. CREATE OrderWarehouseShipmentParcelProvider
        // =========================================================

        foreach (var externalShipment in labelResult.ExternalShipments)
        {
            // Find the original mapping between
            // ExternalShipmentId -> ParcelId
            var rateShipment = rateResponse.Shipments
                .First(x =>
                    x.ShipmentId ==
                    externalShipment.ExternalShipmentId);

            var parcel = returnShipment.Parcels
                .First(x =>
                    x.Id == rateShipment.ParcelId);

            var parcelProvider = new OrderWarehouseShipmentParcelProvider
            {
                OrderWarehouseShipmentProvider = shipmentProvider,

                Parcel = parcel,

                ExternalShipmentId =
                    externalShipment.ExternalShipmentId,

                // This is the actual rate ID returned by provider
                // after buying the label, if available.
                ExternalRateId =
                    externalShipment.ExternalRateId,

                ActualRate =
                    externalShipment.ActualRate,

                Currency =
                    externalShipment.Currency,

                Carrier =
                    externalShipment.Carrier,

                Service =
                    externalShipment.Service,

                TrackingNumber =
                    externalShipment.TrackingCode,

                TrackingUrl =
                    externalShipment.TrackingUrl,

                LabelUrl =
                    externalShipment.LabelUrl
            };

            await _orderWarehouseShipmentParcelProviderRepository
                .AddAsync(parcelProvider, token);

            // This parcel has successfully purchased a label.
            parcel.Status = ParcelStatus.LabelPurchased;
        }

        // =========================================================
        // 11. Update aggregate Return Shipment
        // =========================================================

        returnShipment.SelectedShippingMethod =
            selectedRate.Method;

        returnShipment.SelectedCarrier =
            selectedRate.Carrier;

        returnShipment.FulfillmentShippingMethodName =
            selectedRate.Service;

        returnShipment.ActualShippingRate =
            labelResult.ExternalShipments
                .Sum(x => x.ActualRate);

        returnShipment.ActualDeliveryDays =
            selectedRate.DeliveryDays;

        returnShipment.ActualDeliveryDateGuaranteed =
            selectedRate.DeliveryDateGuaranteed;

        returnShipment.RateSelectedAt =
            DateTime.UtcNow;

        returnShipment.LabelPurchasedAt =
            DateTime.UtcNow;

        returnShipment.LabelPurchaseStatus =
            LabelPurchaseStatus.Purchased;

        returnShipment.Status =
            OrderWarehouseShipmentStatus.LabelPurchased;

        returnShipment.UpdatedAt =
            DateTime.UtcNow;

        // =========================================================
        // 12. Save DB
        // =========================================================

        await _unitOfWork.SaveChangesAsync(token);

        // =========================================================
        // 13. Delete temporary Redis rate data
        // =========================================================

        await _redisService.DeleteAsync(
            RedisKeys.logisticReturnShipmentData(afterSaleId));

        // =========================================================
        // 14. Return fresh logistic data
        // =========================================================

        return await GetLogisticReturnShipmentData(
            afterSaleId,
            token);
    }

    private WarehouseDistance FindWarehouseSatisfiedForAfterSaleShipment(List<WarehouseDistance> warehouseDistances, AfterSales afterSale)
    {
        if (afterSale.AfterSaleType == AfterSaleType.Return)
        {
            return warehouseDistances[0];
        }

        foreach (var warehouseDistance in warehouseDistances)
        {
            var productExchange = new ProductExchangeTo
            {
                ProductVariantId = afterSale.ExchangeItem.ProductVariantId,
                Quantity = afterSale.ExchangeItem.Quantity,
            };

            var stock = await _StockRepository.GetByProductVariantIdAndWarehouseId(productExchange.ProductVariantId, warehouseDistance.WarehouseId);
            if (stock.Available < productExchange.Quantity) continue;
            return warehouseDistance;
        }
        //warehouse allocation
        return warehouseDistances[0];
    }

    private AfterSaleDetailDto MapToAfterSaleDetailDto(
        AfterSales afterSale)
    {
        return new AfterSaleDetailDto
        {
            AfterSaleId = afterSale.Id,

            OrderId = afterSale.OrderId,

            AfterSaleType = afterSale.AfterSaleType,

            ReturnReason = afterSale.ReturnReason,

            ExchangeReason = afterSale.ExchangeReason,

            RequestedAt = afterSale.RequestedAt,

            InspectedAt = afterSale.InspectedAt,

            Note = afterSale.Note,

            AfterSaleItems =
                    new AfterSaleItemDto
                    {
                        OrderItemId =
                            afterSale.Item.OrderItemId,

                        ProductVariantId =
                            afterSale.Item.ProductVariantId,

                        ReturnQuantity =
                            afterSale.Item.ReturnQuantity
                    },



            AfterSaleExchangeItems =

                        new AfterSaleExchangeItemDto
                        {
                            ProductVariantId =
                                afterSale.ExchangeItems.ProductVariantId,

                            ExchangeQuantity =
                                afterSale.ExchangeItems.Quantity
                        },



            PickUpAddress =
                new AfterSaleAddressSnapshotDto
                {
                    ReceiverName =
                            afterSale.AfterSalePickUpAddressSnapshot.ReceiverName,

                    PhoneNumber =
                            afterSale.AfterSalePickUpAddressSnapshot.PhoneNumber,

                    CountryName =
                            afterSale.AfterSalePickUpAddressSnapshot.CountryName,

                    StateProvince =
                            afterSale.AfterSalePickUpAddressSnapshot.StateProvince,

                    City =
                            afterSale.AfterSalePickUpAddressSnapshot.City,

                    PostalCode =
                            afterSale.AfterSalePickUpAddressSnapshot.PostalCode,

                    ProvinceName =
                            afterSale.AfterSalePickUpAddressSnapshot.ProvinceName,

                    WardName =
                            afterSale.AfterSalePickUpAddressSnapshot.WardName,

                    AddressDetail =
                            afterSale.AfterSalePickUpAddressSnapshot.AddressDetail,

                    Latitude =
                            afterSale.AfterSalePickUpAddressSnapshot.Latitude,

                    Longitude =
                            afterSale.AfterSalePickUpAddressSnapshot.Longitude
                },


            DeliveryAddress =
                new AfterSaleAddressSnapshotDto
                {
                    ReceiverName =
                            afterSale.AfterSaleDeliveryAddressSnapshot.ReceiverName,

                    PhoneNumber =
                            afterSale.AfterSaleDeliveryAddressSnapshot.PhoneNumber,

                    CountryName =
                            afterSale.AfterSaleDeliveryAddressSnapshot.CountryName,

                    StateProvince =
                            afterSale.AfterSaleDeliveryAddressSnapshot.StateProvince,

                    City =
                            afterSale.AfterSaleDeliveryAddressSnapshot.City,

                    PostalCode =
                            afterSale.AfterSaleDeliveryAddressSnapshot.PostalCode,

                    ProvinceName =
                            afterSale.AfterSaleDeliveryAddressSnapshot.ProvinceName,

                    WardName =
                            afterSale.AfterSaleDeliveryAddressSnapshot.WardName,

                    AddressDetail =
                            afterSale.AfterSaleDeliveryAddressSnapshot.AddressDetail,

                    Latitude =
                            afterSale.AfterSaleDeliveryAddressSnapshot.Latitude,

                    Longitude =
                            afterSale.AfterSaleDeliveryAddressSnapshot.Longitude
                }

        };
    }
}