using System.Runtime.CompilerServices;
using AutoMapper;
using ef;
using es;

public class OrderService : IOrderService
{
    private readonly IUserAddressRepository _userAddressRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IStockRepository _stockRepository;
    private readonly IProductVariantRepository _productVartiantRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IInventoryService _inventoryService;
    private readonly IWardRepository _wardRepository;
    private readonly IProvinceRepository _provinceRepository;
    private readonly IBaseRepository<Countries> _countryRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly UnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public OrderService()
    {

    }

    public async Task<List<OrderResponseDto>> GetOrdersAsync()
    {
        var orders = await _orderRepository.GetAllAsync();
        return _mapper.Map<List<OrderResponseDto>>(orders);
    }

    public async Task<List<OrderResponseDto>> GetMyOrdersAsync()
    {
        int userId = _currentUserService.UserId;
        var myOrders = _orderRepository.GetOrdersByUserIdAsync(userId);
        return _mapper.Map<List<OrderResponseDto>>(myOrders);
    }
    
    public async Task<List<OrderResponseDto>> GetOrdersByUserIdAsync(int userId)
    {
        var userOrders = await _orderRepository.GetOrdersByUserIdAsync(userId);
        return _mapper.Map<List<OrderResponseDto>>(userOrders);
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

    //Nghiệp vụ tạo order
    public async Task AddOrderAsync(CreateOrderDto dto)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            if (dto.CountryName == null) throw new BadRequestException("trường quốc gia bắt buộc.");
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
            //check province return 1 warehouse thỏa
            var nearWarehouseId = await GetNearestAvailableWarehouseAsync(availableStocks, dto.ProvinceID);

            //reserve stock, record inventory transaction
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
            order.PaymentState = PaymentStatus.Pending;
            order.ShippingFee = 0;
            order.ShippingAddress = $"{dto.ShippingAddress}, {dto.WardID}, {dto.ProvinceID}, {dto.City}, {dto.PostalCode}, {dto.CountryName}";
            order.OrderItems = orderItems;
            order.CreatedAt = DateTime.UtcNow;
            order.UpdatedAt = DateTime.UtcNow;
            await _orderRepository.AddAsync(order);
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

        if (order.PaymentState == PaymentStatus.Paid)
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

        order.ReceiverName = dto.ReceiverName;
        order.ReceiverPhone = dto.ReceiverPhone;
        order.ShippingAddress = $"{dto.ShippingAddress}, {dto.WardID}, {dto.ProvinceID}, {dto.City}, {dto.PostalCode}, {dto.CountryName}";
        //sau này tính toán phí này dựa trên thông tin địa chỉ mới để tính shipping fee và cập nhật lại cho đúng
        order.ShippingFee = 0;
        order.UpdatedAt = DateTime.UtcNow;

        await _orderRepository.UpdateAsync(order);

        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteOrderByIdAsync(int orderId)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var order = await _orderRepository.GetByIDAsync(orderId);
            if (order == null) throw new NotFoundException("Không tìm thấy đơn hàng hiện tại.");
            if (order?.OrderState != OrderStatus.Pending) throw new BadRequestException("đơn hàng đã được xác nhận không thể hủy đơn.");
            if (order?.PaymentState == PaymentStatus.Paid) throw new BadRequestException("đơn hàng đã được thanh toán thành công không thể hủy đơn.");
            foreach(var orderItem in order.OrderItems)
            {
                await _inventoryService.ReleaseStockAsync(new ReleaseInventoryDto
                {
                    ProductVariantID = orderItem.ProductVariantID,
                    WarehouseID = orderItem.WarehouseId,
                    ReleasedProductQuantity = orderItem.Quantity
                });
            }
            
            await _orderRepository.DeleteByIdAsync(orderId);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

}