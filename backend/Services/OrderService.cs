using System.Runtime.CompilerServices;
using AutoMapper;
using ef;
using es;

public class OrderService : IOrderService
{
    private readonly IShipmentMethodRepository _shipmentMethodRepository;
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly IUserAddressRepository _userAddressRepository;
    private readonly ICancelRequestRepository _cancelRequestRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IStockRepository _stockRepository;
    private readonly IProductVariantRepository _productVartiantRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IInventoryService _inventoryService;
    private readonly IWardRepository _wardRepository;
    private readonly IOrderItemRepository _orderItemRepository;
    private readonly IProvinceRepository _provinceRepository;
    private readonly IBaseRepository<Countries> _countryRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IShipmentRepository _shipmentRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IPaymentService _paymentService;
    private readonly IOrderAllocationRepository _orderAllocationRepository;
    private readonly IShippingService _shippingService;
    private readonly IShipmentItemService _shipmentItemService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public OrderService(IShipmentMethodRepository shipmentMethodRepository
    , IPaymentMethodRepository paymentMethodRepository
    , IOrderAllocationRepository orderAllocationRepository
    , IUserAddressRepository userAddressRepository
    , ICancelRequestRepository cancelRequestRepository
    , IWarehouseRepository warehouseRepository
    , IStockRepository stockRepository
    , IProductVariantRepository productVartiantRepository
    , IOrderRepository orderRepository
    , IInventoryService inventoryService
    , IWardRepository wardRepository
    , IOrderItemRepository orderItemRepository
    , IProvinceRepository provinceRepository
    , IBaseRepository<Countries> countryRepository
    , IPaymentRepository paymentRepository
    , IShipmentRepository shipmentRepository
    , ICurrentUserService currentUserService
    , IPaymentService paymentService
    , IShippingService shippingService
    , IUnitOfWork unitOfWork
    , IMapper mapper
)
    {
        _orderAllocationRepository = orderAllocationRepository;
        _shipmentMethodRepository = shipmentMethodRepository;
        _paymentMethodRepository = paymentMethodRepository;
        _userAddressRepository = userAddressRepository;
        _cancelRequestRepository = cancelRequestRepository;
        _warehouseRepository = warehouseRepository;
        _stockRepository = stockRepository;
        _productVartiantRepository = productVartiantRepository;
        _orderRepository = orderRepository;
        _inventoryService = inventoryService;
        _wardRepository = wardRepository;
        _orderItemRepository = orderItemRepository;
        _provinceRepository = provinceRepository;
        _countryRepository = countryRepository;
        _paymentRepository = paymentRepository;
        _shipmentRepository = shipmentRepository;
        _currentUserService = currentUserService;
        _paymentService = paymentService;
        _shippingService = shippingService;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    //update orderItem quantity when the order state is pending
    public async Task UpdateOrderItemQuantityByOrderItemIdAsync(int orderId, int orderItemId, int quantity)
    {
        var orderItem = await _orderItemRepository.GetByIDAsync(orderItemId);
        if (orderItem == null) throw new NotFoundException("Không tìm thấy sản phẩm này trong đơn hàng của bạn.");
        if (orderItem.OrderID != orderId) throw new BadRequestException("sản phẩm này không thuộc đơn hàng này của bạn.");
        bool isFullFill = await _inventoryService.isAvailableQuantityFullfill(orderItem.ProductVariantID, quantity);
        if (!isFullFill) throw new BadRequestException("Số lượng đặt vượt quá số hàng có thể cung cấp của hệ thống");
        //chỉnh lại reserve
        await _orderItemRepository.UpdateOrderItemQuantityByOrderItemIdAsync(orderItemId, quantity);

    }
    //delete orderItem when order state is pending
    public async Task DeleteOrderItemByOrderItemIdAsync(int orderId, int orderItemId)
    {
        var orderItem = await _orderItemRepository.GetByIDAsync(orderItemId);
        if (orderItem == null) throw new NotFoundException("Không tìm thấy sản phẩm này trong đơn hàng của bạn.");
        if (orderItem.OrderID != orderId) throw new BadRequestException("sản phẩm này không thuộc đơn hàng này của bạn.");
        var order = await _orderRepository.GetByIDAsync(orderId);
        if (order?.OrderItems.Count == 1) throw new BadRequestException("đơn hàng chỉ còn 1 mặt hàng, không thể xóa mặt hàng hiện tại.");
        await _orderItemRepository.DeleteByIdAsync(orderItemId);
    }

    //get all orders
    public async Task<List<OrderResponseDto>> GetOrdersAsync()
    {
        var orders = await _orderRepository.GetAllAsync();
        return _mapper.Map<List<OrderResponseDto>>(orders);
    }
    //get all of my current orders
    public async Task<List<OrderResponseDto>> GetMyOrdersAsync()
    {
        int userId = _currentUserService.UserId;
        var myOrders = _orderRepository.GetOrdersByUserIdAsync(userId);
        return _mapper.Map<List<OrderResponseDto>>(myOrders);
    }
    //get order by userID
    public async Task<List<OrderResponseDto>> GetOrdersByUserIdAsync(int userId)
    {
        var userOrders = await _orderRepository.GetOrdersByUserIdAsync(userId);
        return _mapper.Map<List<OrderResponseDto>>(userOrders);
    }
    public async Task DeleteOrderByIdAsync(int orderId)
    {
        await _orderRepository.DeleteByIdAsync(orderId);
    }
    private async Task<List<int>> GetAvailableWarehousesAsync(List<OrderItemDto> Items)
    {
        var itemIds = Items.Select(x => x.productVariantId).Distinct().ToList();
        var stocks = await _stockRepository.GetAllProductVariantStocks(itemIds);
        var AvailableWarehouseId = new List<int>();

        foreach (var warehouseStock in stocks.GroupBy(x => x.WarehouseID))
        {
            var isAvailable = true;
            foreach (var item in Items)
            {
                var stock = warehouseStock.FirstOrDefault(x => x.ProductVariantID == item.productVariantId);
                if (stock == null || stock.OnHand - stock.ReservedQuantity < item.Quantity) { isAvailable = false; break; }
            }
            if (isAvailable) AvailableWarehouseId.Add(warehouseStock.Key);
        }
        return AvailableWarehouseId;
    }

    private async Task<int> GetNearestAvailableWarehouseAsync(List<int> warehouseIds, int? provinceId)
    {
        //gọi repository lấy provinceId của warehouseId check xem có == provinceId trả true, ko thì false,thằng nào thỏa lấy ra, ko thì lấy bất kỳ
        var warehouses = await _warehouseRepository.GetByWarehouseIds(warehouseIds);
        var nearestWarehouse = warehouses.FirstOrDefault(x => x.ProvinceId == provinceId);
        var nearestWarehouseId = nearestWarehouse?.WarehouseID ?? warehouseIds.First();

        return nearestWarehouse?.WarehouseID ?? warehouseIds.First();
    }

    private decimal CalculateTotalProductPrice(ICollection<OrderItem> orderItems)
    {

        return orderItems.Sum(x => x.TotalPrice);
    }
    //phải có nghiệp vụ khi user chọn shipping method trong order thì nó gửi backend cùng các warehouse thỏa mãn và chọn ra ship tốt nhất hiển thị lên frontend trước khi user bấm đặt hàng
    //Nghiệp vụ tạo order
    public async Task AddOrderAsync(CreateOrderDto dto)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            if (dto.CountryName == null) throw new BadRequestException("trường quốc gia bắt buộc.");
            var paymentMethod = await _paymentMethodRepository.GetByIDAsync(dto.PaymentMethodId);
            if (paymentMethod == null) throw new NotFoundException("phương thức thanh toán không tồn tại.");
            //kiểm tra có hàng nào có số lượng đặt vượt số lượng có sẵn ko
            var unFullFilled = await _inventoryService.isAvailableQuantityFullfillForEachOrderItem(dto.Items);

            if (unFullFilled.Any())
            {
                throw new BadRequestException($"Số lượng đặt của các mặt hàng có mã [{unFullFilled}] vượt quá số hàng có thể cung cấp của hệ thống");
            }

            if (dto.CountryName == "Vietnam")
            {
                var province = await _provinceRepository.GetByIDAsync(dto.ProvinceID);

                if (province == null)
                    throw new BadRequestException("Tỉnh/thành phố không tồn tại.");

                var ward = await _wardRepository.GetByIDAsync(dto.WardID);

                if (ward == null)
                    throw new BadRequestException("Phường/xã không tồn tại.");

                if (!await _wardRepository.IsValidWardAsync(dto.WardID, dto.ProvinceID))
                    throw new BadRequestException(
                        "Phường/xã không thuộc tỉnh/thành phố đã chọn.");
            }
            else
            {
                if (paymentMethod?.PaymentName == "COD") throw new BadRequestException("Khu vực của bạn không hỗ trợ thanh toán COD, vui lòng chọn phương thức thanh toán khác.");
                if (string.IsNullOrWhiteSpace(dto.City))
                    throw new BadRequestException("Thành phố là bắt buộc.");

                if (string.IsNullOrWhiteSpace(dto.StateProvince))
                    throw new BadRequestException("Thông tin bang/tỉnh là bắt buộc.");

                if (string.IsNullOrWhiteSpace(dto.PostalCode))
                    throw new BadRequestException("Mã bưu chính là bắt buộc.");
            }

            var variantIds = dto.Items.Select(x => x.productVariantId).Distinct().ToList();
            var notExistedProduct = await _productVartiantRepository.GetNotExistedProductAsync(variantIds);
            if (notExistedProduct.Any()) throw new BadRequestException($"Có các sản phẩm [{string.Join(", ", notExistedProduct)}] " + "không còn được bán hoặc không còn tồn tại.");
            //check các warehouse đủ tồn kho
            var availableStocks = await GetAvailableWarehousesAsync(dto.Items);
            if (!availableStocks.Any()) throw new BadRequestException("store ko còn đủ hàng");
            //khi tạo order thì gọi lại hàm xử lý shipping allocation vì trong lúc ở /checkout và lúc đặt order có thể warehouse stock đã thay đổi,gọi trả về rates cả warehouse ứng với từng orderitem để hiển thị item đó lấy từ kho nào
            //trả về shipping rates với warehouse group
            var nearWarehouseId = await GetNearestAvailableWarehouseAsync(availableStocks, dto.ProvinceID);

            //reserve stock, record inventory transaction của warehouse
            //ghi vô OrderAllocation
            // var orderAllocation = await _orderAllocationRepository.RecordOrderAllocation(nearWarehouseId);
            // if (orderAllocation == null) throw new BadRequestException("lỗi record orderAllocation");
            foreach (var item in dto.Items)
            {
                await _inventoryService.ReserveStockAsync(new ReserveInventoryDto
                {
                    ProductVariantID = item.productVariantId,
                    WarehouseID = nearWarehouseId,
                    ReservedProductQuantity = item.Quantity
                });
            }

            //add stock
            var productVariants = await _productVartiantRepository.GetAllProductVariantByIdsAsync(variantIds);
            var order = _mapper.Map<Order>(dto);

            var orderItems =
                _mapper.Map<List<OrderItem>>(dto.Items);
            var productPriceDictionary = productVariants.ToDictionary(x => x.ProductVariantID, y => y.Price);
            foreach (var orderItem in orderItems)
            {
                if (!productPriceDictionary.TryGetValue(orderItem.ProductVariantID, out var unitPrice))
                {
                    throw new BadRequestException($"Không tìm thấy giá sản phẩm {orderItem.ProductVariantID}.");
                }
                orderItem.UnitPrice = unitPrice;
                orderItem.WarehouseId = nearWarehouseId;
            }
            order.OrderItems = orderItems;

            order.SubTotal =
                CalculateTotalProductPrice(orderItems);
            order.OrderState = OrderStatus.Pending;
            order.ShippingFee = 0;
            order.ShippingAddress = $"{dto.ShippingAddress}, {dto.WardID}, {dto.ProvinceID}, {dto.City}, {dto.PostalCode}, {dto.CountryName}";
            order.OrderItems = orderItems;
            order.CreatedAt = DateTime.UtcNow;
            order.UpdatedAt = DateTime.UtcNow;
            await _orderRepository.AddAsync(order);
            await _unitOfWork.SaveChangesAsync();
            //tạo record payment pending

            var payment = await _paymentService.CreateAsync(
                    new CreatePaymentRequest
                    {
                        OrderId = order.OrderID,
                        PaymentMethodId = dto.PaymentMethodId,
                        Amount = order.TotalAmount
                    });

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

    }
    //Nghiệp vụ cập nhật thông tin chung của order
    public async Task UpdateOrderByIdAsync(
     int orderId,
     UpdateOrderDto dto)
    {

        var order = await _orderRepository.GetByIDAsync(orderId);
        var payment = await _paymentRepository.GetPaymentByOrderId(orderId);
        var currentPaymentMethod = await _paymentMethodRepository.GetByIDAsync(payment?.PaymentMethodId);
        var RequestedPaymentMethod = await _paymentMethodRepository.GetByIDAsync(dto.PaymentMethodId);
        if (payment == null) throw new NotFoundException("Không tìm thấy thông tin trạng thái thanh toán của đơn hàng.");
        if (payment.OrderId != orderId) throw new BadRequestException("thông tin thanh toán hiện không thuộc đơn hàng trên");
        if (order == null)
        {
            throw new NotFoundException(
                $"Không tìm thấy đơn hàng {orderId}.");
        }

        if (order.OrderState != OrderStatus.Pending)
        {
            throw new BadRequestException(
                "Đơn hàng của bạn đã được xét duyệt, " +
                "không thể thay đổi thông tin đơn hàng.");
        }

        if (payment.PaymentStatus == PaymentStatus.Paid)
        {
            throw new BadRequestException(
                "Đơn hàng của bạn đã được thanh toán, " +
                "không thể thay đổi thông tin đơn hàng.");
        }


        if (string.IsNullOrWhiteSpace(dto.CountryName))
        {
            throw new BadRequestException(
                "Trường quốc gia bắt buộc.");
        }

        if (dto.CountryName == "Vietnam")
        {
            if (dto.ProvinceID == null)
            {
                throw new BadRequestException(
                    "Tỉnh/thành phố là bắt buộc.");
            }

            if (dto.WardID == null)
            {
                throw new BadRequestException(
                    "Phường/xã là bắt buộc.");
            }

            var province =
                await _provinceRepository.GetByIDAsync(
                    dto.ProvinceID.Value);

            if (province == null)
            {
                throw new BadRequestException(
                    "Tỉnh/thành phố không tồn tại.");
            }

            var ward =
                await _wardRepository.GetByIDAsync(
                    dto.WardID.Value);

            if (ward == null)
            {
                throw new BadRequestException(
                    "Phường/xã không tồn tại.");
            }

            if (!await _wardRepository.IsValidWardAsync(
                    dto.WardID.Value,
                    dto.ProvinceID.Value))
            {
                throw new BadRequestException(
                    "Phường/xã không thuộc tỉnh/thành phố đã chọn.");
            }
        }

        else
        {

            if (RequestedPaymentMethod?.PaymentName == "COD") throw new BadRequestException("Khu vực của bạn không hỗ trợ thanh toán COD, vui lòng thanh toán online.");
            if (string.IsNullOrWhiteSpace(dto.City))
            {
                throw new BadRequestException(
                    "Thành phố là bắt buộc.");
            }

            if (string.IsNullOrWhiteSpace(dto.StateProvince))
            {
                throw new BadRequestException(
                    "Thông tin bang/tỉnh là bắt buộc.");
            }

            if (string.IsNullOrWhiteSpace(dto.PostalCode))
            {
                throw new BadRequestException(
                    "Mã bưu chính là bắt buộc.");
            }
        }

        //logic đổi phương thức thanh toán
        if (currentPaymentMethod?.PaymentCode != "COD" && RequestedPaymentMethod?.PaymentCode == "COD") throw new BadRequestException("Không thể chuyển đổi thanh toán online sang phương thức COD.");
        if (currentPaymentMethod?.PaymentCode == "COD" && order.OrderState != OrderStatus.Pending && RequestedPaymentMethod?.PaymentCode != "COD") throw new BadRequestException("Không thể đổi phương thức thanh toán COD sang online khi đơn hàng đã được xét duyệt.");
        payment.PaymentMethodId = dto.PaymentMethodId;
        order.ReceiverName = dto.ReceiverName;
        order.ReceiverPhone = dto.ReceiverPhone;
        order.ShippingAddress = $"{dto.ShippingAddress}, {dto.WardID}, {dto.ProvinceID}, {dto.City}, {dto.PostalCode}, {dto.CountryName}";
        //sau này tính toán phí này dựa trên thông tin địa chỉ mới để tính shipping fee và cập nhật lại cho đúng
        order.ShippingFee = 0;
        order.UpdatedAt = DateTime.UtcNow;

        await _orderRepository.UpdateAsync(order);

        await _unitOfWork.SaveChangesAsync();
    }

    //hàm bổ trợ nghiệp vụ xóa order
    private async Task DeleteOrderByIdAsync(Order order)
    {

        foreach (var orderItem in order.OrderItems)
        {
            await _inventoryService.ReleaseStockAsync(new ReleaseInventoryDto
            {
                ProductVariantID = orderItem.ProductVariantID,
                WarehouseID = orderItem.WarehouseId,
                ReleasedProductQuantity = orderItem.Quantity
            });
        }

        //không xóa order, chỉ chuyển state, để lưu lại cho audit, thống kê sau này
        if (order.OrderState != OrderStatus.Pending)
        {
            var shipment = await _shipmentRepository.GetByOrderId(order.OrderID);
            if (!shipment.Any()) throw new NotFoundException("Không tìm thấy thông tin shipment của đơn hàng này...Lỗi nghiệp vụ!.");
            shipment.ForEach(x => x.ShipmentStatus = ShipmentStatus.Cancelled);
        }
        order.OrderState = OrderStatus.Cancelled;
        var payment = await _paymentRepository.GetPaymentByOrderId(order.OrderID);
        if (payment == null) throw new NotFoundException("Không tìm thấy thoogn tin trang thái thanh toán đơn hàng.");
        await _paymentRepository.DeleteByIdAsync(payment.PaymentId);
    }


    public async Task ConfirmOrderAsync(int orderId)
    {
        var order = await _orderRepository.GetByIDAsync(orderId);
        if (order == null) throw new NotFoundException("Không tìm thấy đơn hàng này.");
        if (order.OrderState != OrderStatus.Pending) throw new BadRequestException("trạng thái đơn hàng phải đang chờ mới có thể xác nhận.");
        var payment = await _paymentRepository.GetPaymentByOrderId(orderId);
        if (payment == null) throw new NotFoundException("không tìm thấy thông tin trạng thái thanh toán của đơn hàng (lỗi nghiệp vụ).");
        var paymentMethod = await _paymentMethodRepository.GetByIDAsync(payment.PaymentMethodId);
        if (paymentMethod?.PaymentName != "COD" && payment.PaymentStatus != PaymentStatus.Paid) throw new BadRequestException("đơn hàng phải được thanh toán trước nếu khách hàng chọn thanh toán online.");
        order.OrderState = OrderStatus.Confirmed;
        var shipmentMethod = await _shipmentMethodRepository.GetByIDAsync(order.ShippingMethodId);
        var shipmentRecord = await _shipmentRepository.AddAsync(new Shipment
        {
            OrderId = orderId,
            ShippingMethodId = order.ShippingMethodId,
            ShipmentStatus = ShipmentStatus.Processing,
            CreatedAt = DateTime.UtcNow
        });
        // var shipmentItems = await _shipmentItemRepository.GetAllShipmentItemsByShipmentId(shipmentRecord.shipmentId);
        // await _shipmentItemRepository.AddShipmentItem(shipmentItems);

        await _unitOfWork.SaveChangesAsync();
    }

    public async Task ProcessingOrderAsync(int orderId)
    {
        var order = await _orderRepository.GetByIDAsync(orderId);
        if (order == null) throw new NotFoundException("Không tìm thấy đơn hàng này.");
        if (order.OrderState != OrderStatus.Confirmed) throw new BadRequestException("trạng thái đơn hàng phải được xác nhận trước khi tiến hành xử lý.");
        order.OrderState = OrderStatus.Processing;
        await _unitOfWork.SaveChangesAsync();
    }
    public async Task ShippingOrderAsync(int orderId)
    {
        var order = await _orderRepository.GetByIDAsync(orderId);
        if (order == null) throw new NotFoundException("Không tìm thấy đơn hàng này.");
        if (order.OrderState != OrderStatus.Processing) throw new BadRequestException("trạng thái đơn hàng phải đang được xử lý trước khi tiến hành vận chuyển.");
        order.OrderState = OrderStatus.Shipping;
        //chuyển trạng thái shipment
        var shipments = await _shipmentRepository.GetByOrderId(orderId);
        if (!shipments.Any()) throw new NotFoundException("Không tìm thấy thông tin vận chuyển của đơn hàng.");
        shipments.ForEach(x =>
        {
            if (x.OrderId != orderId) throw new BadRequestException("thông tin vận chuyển của đơn hàng không đúng.");
            x.ShipmentStatus = ShipmentStatus.PickedUp;
        });


        var orderItems = await _orderItemRepository.GetOrderItemsByOrderIdAsync(orderId);
        if (!orderItems.Any()) throw new NotFoundException("không tìm thấy sản phẩm trong order của khách hàng.");

        foreach (var orderItem in orderItems)
        {
            await _inventoryService.SaleStockAsync(new SaleInventoryDto
            {
                ProductVariantID = orderItem.ProductVariantID,
                WarehouseID = orderItem.WarehouseId,
                SaleProductQuantity = orderItem.Quantity
            });

        }
        await _unitOfWork.SaveChangesAsync();
    }

    //tạm thời admin làm phần này luôn
    public async Task DeliverOrderAsync(int orderId)
    {
        var order = await _orderRepository.GetByIDAsync(orderId);
        if (order == null) throw new NotFoundException("Không tìm thấy đơn hàng này.");
        if (order.OrderState != OrderStatus.Shipping) throw new BadRequestException("trạng thái đơn hàng phải đang được vận chuyển trước khi đến tay khách hàng.");
        order.OrderState = OrderStatus.Delivered;
        var orderItems = await _orderItemRepository.GetOrderItemsByOrderIdAsync(orderId);
        if (!orderItems.Any()) throw new NotFoundException("không tìm thấy sản phẩm trong order của khách hàng.");
        var shipment = await _shipmentRepository.GetByOrderId(orderId);
        if (shipment == null) throw new NotFoundException("Không tìm thấy thông tin vận chuyển của đơn hàng.");
        shipment.ForEach(x =>
        {
            if (x.OrderId != orderId) throw new BadRequestException("thông tin vận chuyển của đơn hàng không đúng.");
            x.ShipmentStatus = ShipmentStatus.Delivered;
        });

        //check if Vietnam
    }
    //----------
    //user request cancel order->order pending->cancel->else ->request
    public async Task CancelOrderRequestAsync(int orderId, CancelOrderRequestDto dto)
    {
        int userId = _currentUserService.UserId;
        var order = await _orderRepository.GetByIDAsync(orderId);
        var payment = await _paymentRepository.GetPaymentByOrderId(orderId);
        if (payment == null) throw new NotFoundException("không tìm thấy thông tin trạng thái thanh toán của đơn hàng (lỗi nghiệp vụ).");
        if (order == null) throw new NotFoundException("Không tìm thấy đơn hàng này.");
        var orderItems = await _orderItemRepository.GetOrderItemsByOrderIdAsync(orderId);
        if (!orderItems.Any()) throw new NotFoundException("không tìm thấy sản phẩm trong order của khách hàng.");
        if (order.OrderState == OrderStatus.Delivered) throw new BadRequestException("Hàng đã được giao đến bạn, không thể hủy đơn. Nếu hàng có vấn đề, vui lòng yêu cầu trả hàng. Xin cảm ơn khách yêu ạ.");
        if (order.OrderState == OrderStatus.Pending && payment.PaymentStatus != PaymentStatus.Paid) await DeleteOrderByIdAsync(order);
        if (dto.Reason == CancellationReasons.Other && String.IsNullOrEmpty(dto.Content)) throw new BadRequestException("Cần điền lý do hủy.");
        var cancelRequest = _mapper.Map<CancellationRequest>(dto);
        cancelRequest.OrderId = orderId;
        cancelRequest.UserID = userId;
        cancelRequest.RequestedAt = DateTime.UtcNow;
        cancelRequest.CancellationRequestState = CancellationRequestStates.Pending;
        await _cancelRequestRepository.AddAsync(cancelRequest);
        await _unitOfWork.SaveChangesAsync();

    }

    //admin approve cancel request
    public async Task ApproveCancelRequest(int cancelRequestId)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var cancelRequest = await _cancelRequestRepository.GetByIDAsync(cancelRequestId);
            if (cancelRequest == null) throw new NotFoundException("Không tìm thấy cancel request này.");
            var order = await _orderRepository.GetByIDAsync(cancelRequest.OrderId);
            if (order == null) throw new NotFoundException("Không tìm thấy đơn hàng yêu cầu hủy.");
            cancelRequest.CancellationRequestState = CancellationRequestStates.Approved;
            var payment = await _paymentRepository.GetPaymentByOrderId(order.OrderID);
            if (payment == null) throw new NotFoundException("không tìm thấy thông tin trạng thái thanh toán của đơn hàng (lỗi nghiệp vụ).");
            await DeleteOrderByIdAsync(order);
            var shipments = await _shipmentRepository.GetByOrderId(cancelRequest.OrderId);
            if (!shipments.Any()) throw new NotFoundException("Không tìm thấy thông tin vận chuyển của đơn hàng.");
            shipments.ForEach(x =>
            {
                if (x.OrderId != cancelRequest.OrderId) throw new BadRequestException("thông tin vận chuyển của đơn hàng không đúng.");
                x.ShipmentStatus = ShipmentStatus.Cancelled;
            });

            if (payment.PaymentStatus == PaymentStatus.Paid) await _paymentService.Refund(order.UserID);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    //admin reject cancel request
    public async Task RejectCancelRequest(int cancelRequestId)
    {
        var cancelRequest = await _cancelRequestRepository.GetByIDAsync(cancelRequestId);
        if (cancelRequest == null) throw new NotFoundException("Không tìm thấy cancel request này.");
        if (cancelRequest.CancellationRequestState == CancellationRequestStates.Approved) throw new BadRequestException("Trạng thái yêu cầu hủy đã được đồng ý, không thể từ chối.");
        if (cancelRequest.CancellationRequestState == CancellationRequestStates.Rejected) throw new BadRequestException("Trạng thái yêu cầu hủy đã bị từ chối.");
        cancelRequest.CancellationRequestState = CancellationRequestStates.Rejected;
        await _unitOfWork.SaveChangesAsync();
    }



    //--------- tạm thời bỏ trạng thái return(return là 1 quy trình khác ko thuộc shipping)


}