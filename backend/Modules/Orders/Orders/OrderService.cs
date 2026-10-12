using System.Runtime.CompilerServices;
using AutoMapper;
using ef;
using es;
using InteractHub.Api.Infrastructure.Redis;
using Microsoft.AspNetCore.Http.HttpResults;
using StackExchange.Redis;
using Order = es.Order;

public class OrderService : IOrderService
{
    
    private readonly IShipmentMethodRepository _shipmentMethodRepository;
    private readonly ICartService _cartService;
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
    private readonly ICartRepository _cartRepository;
    private readonly IProductRepository _productRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IOptionValueRepository _optionValueRespository;
    private readonly IOrderAllocationRepository _orderAllocationRepository;
    private readonly IShippingService _shippingService;
    private readonly IRedisService _redisService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public OrderService(IShipmentMethodRepository shipmentMethodRepository,
    ICartRepository cartRepository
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
    , IShippingService shippingService,
    ICartService cartService
    , IUnitOfWork unitOfWork
    , IMapper mapper
)
    {
        _cartService = cartService;
        _cartRepository = cartRepository;
        _productVariantRepository = productVartiantRepository;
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

//flow: lấy sessionId fe gửi về, dùng nó lấy cache về -> lôi toàn bộ data checkout và kiểm tra lại với trong db xem có bị thay đổi gì ko
//->nếu có thay đổi thì tạo model chung đại diện cho từng loại thay đổi với thông tin chi tiết và gửi vô session để lưu
//-> session group từng change->tạo impact với từng loại change 1 lần -> lấy những impact ra và cập nhật với từng loại change có message
//-> cập nhật lại tổng thể data checkout -> clear CheckoutSession changes -> lưu vô redis cache -> map qua resultDto trả về data updated mới

  
private async Task<CheckoutResultDto> CreateOrderAsync(
    CheckoutSession session)
{
    await using var transaction =
        await _unitOfWork.BeginTransactionAsync();

    try
    {
        // ==============================================
        // 1. ORDER
        // ==============================================

        var order = BuildOrder(session);

        await _orderRepository.AddAsync(order);


        // ==============================================
        // 2. INVENTORY
        // ==============================================

        await _inventoryService
            .ReserveForOrderAsync(
                order,
                session);


        // ==============================================
        // 3. PROMOTION
        // ==============================================

        await _promotionService
            .ReserveForOrderAsync(
                order,
                session);


        // ==============================================
        // 4. SNAPSHOTS
        // ==============================================

        await _orderSnapshotService
            .CreateSnapshotsAsync(
                order,
                session);


        // ==============================================
        // 5. ESTIMATE
        // ==============================================

        var estimateShipments =
            BuildShipmentEstimates(
                order,
                session);

        await _estimateShipmentRepository
            .AddRangeAsync(
                estimateShipments);


        var estimateParcels =
            BuildParcelEstimates(
                order,
                session,
                estimateShipments);

        await _estimateParcelRepository
            .AddRangeAsync(
                estimateParcels);


        // ==============================================
        // 6. ACTUAL FULFILLMENT
        // ==============================================

        var orderWarehouses =
            BuildOrderWarehouses(
                order,
                session,
                estimateShipments,
                estimateParcels);

        await _orderWarehouseRepository
            .AddRangeAsync(
                orderWarehouses);


        // ==============================================
        // 7. PAYMENT
        // ==============================================

        await _paymentService
            .CreateAsync(
                order,
                session);


        // ==============================================
        // 8. COMMIT
        // ==============================================

        await transaction.CommitAsync();


        // ==============================================
        // 9. NOTIFICATION
        // ==============================================

        await _notificationService
            .NotifyOrderCreatedAsync(order);


        return BuildCheckoutResultDto(session);
    }
    catch
    {
        await transaction.RollbackAsync();
        throw;
    }
}

private List<OrderWarehouse> BuildOrderWarehouses(
    es.Order order,
    CheckoutSession session,
    List<EstimatedShipment> estimateShipments,
    List<EstimateParcel> estimateParcels)
{
    var result = new List<OrderWarehouse>();

    // ProductVariantId
    //     → OrderItemId
    var orderItemMap =
        order.OrderItems
            .ToDictionary(
                x => x.ProductVariantId,
                x => x);

    // EstimateShipment
    // WarehouseId
    //     → EstimateShipment
    var estimateShipmentMap =
        estimateShipments
            .ToDictionary(
                x => x.WarehouseId);

    // Group checkout shipment data by warehouse
    var warehouseGroups =
        session.Shipments
            .SelectMany(x =>
                x.Shipments.Select(shipment => new
                {
                    ProductVariantId =
                        x.ProductVariantId,

                    ProductQuantity =
                        shipment.Quantity,

                    Shipment =
                        shipment
                }))
            .GroupBy(x => x.Shipment.WarehouseId);

    foreach (var warehouseGroup in warehouseGroups)
    {
        var warehouseId =
            warehouseGroup.Key;

        var orderWarehouse =
            new OrderWarehouse
            {
                OrderId =
                    order.Id,

                WarehouseId =
                    warehouseId,

                TotalQuantity =
                    warehouseGroup.Sum(
                        x => x.ProductQuantity),

                Status =
                    OrderWarehouseStatus.Pending,

                CheckoutShippingCost =
                    warehouseGroup
                        .SelectMany(x =>
                            GetShippingRateForSelectedMethod(
                                session,
                                x.ProductVariantId,
                                x.Shipment))
                        .Sum(x => x.Rate),

                ActualShippingCost = 0,

                CreatedAt =
                    DateTime.UtcNow,

                Items = [],
                Shipments = []
            };

        // ==============================================
        // ORDER WAREHOUSE ITEMS
        // ==============================================

        var warehouseItems =
            warehouseGroup
                .GroupBy(x => x.ProductVariantId);

        foreach (var itemGroup in warehouseItems)
        {
            var productVariantId =
                itemGroup.Key;

            var orderItem =
                orderItemMap[productVariantId];

            var quantity =
                itemGroup.Sum(
                    x => x.ProductQuantity);

            var shippingRate =
                GetShippingRateForProduct(
                    session,
                    productVariantId,
                    itemGroup
                        .Select(x => x.Shipment)
                        .ToList());

            var warehouseItem =
                new OrderWarehouseItem
                {
                    OrderItemId =
                        orderItem.Id,

                    ProductVariantId =
                        productVariantId,

                    Quantity =
                        quantity,

                    CheckoutShippingRatePerUnit =
                        quantity == 0
                            ? 0
                            : shippingRate / quantity,

                    CheckoutShippingType =
                        GetSelectedShippingMethod(
                            session,
                            productVariantId)
                };

            orderWarehouse.Items.Add(
                warehouseItem);
        }

        // ==============================================
        // SHIPMENTS
        // ==============================================

        var shipmentGroups =
            warehouseGroup
                .GroupBy(x =>
                    x.Shipment.FulfillmentShipmentId);

        var shipmentNumber = 1;

        foreach (var shipmentGroup in shipmentGroups)
        {
            var first =
                shipmentGroup.First().Shipment;

            var selectedRate =
                GetShippingRateForShipment(
                    session,
                    shipmentGroup);

            var actualShipment =
                new OrderWarehouseShipment
                {
                    OrderWarehouse =
                        orderWarehouse,

                    ShipmentNumber =
                        $"SHP-{shipmentNumber++:000}",

                    Status =
                        ShipmentStatus.Pending,

                    CheckoutShippingCost =
                        selectedRate.Rate,

                    CheckoutShippingMethod =
                        selectedRate.Method,

                    CheckoutShippingMethodName =
                        selectedRate.Service,

                    SelectedShippingMethod =
                        selectedRate.Method,

                    SelectedCarrier =
                        selectedRate.Carrier,

                    ActualShippingRate =
                        selectedRate.Rate,

                    ActualShippingCurrency =
                        selectedRate.Currency,

                    ActualDeliveryDays =
                        selectedRate.DeliveryDays,

                    ActualDeliveryDateGuaranteed =
                        selectedRate.DeliveryDateGuaranteed,

                    ShipmentPackingStatus =
                        ShipmentPackingStatus.Pending,

                    CreatedAt =
                        DateTime.UtcNow,

                    IsManuallyAdjusted =
                        false,

                    // Link to estimate
                    SourceEstimateShipmentId =
                        estimateShipmentMap.TryGetValue(
                            warehouseId,
                            out var estimate)
                                ? estimate.Id
                                : null
                };

            // ==========================================
            // SHIPMENT ITEMS
            // ==========================================

            foreach (var item in shipmentGroup)
            {
                var orderItem =
                    orderItemMap[
                        item.ProductVariantId];

                var warehouseItem =
                    orderWarehouse.Items
                        .First(x =>
                            x.ProductVariantId ==
                            item.ProductVariantId);

                actualShipment.Items.Add(
                    new OrderWarehouseShipmentItem
                    {
                        OrderWarehouseItem =
                            warehouseItem,

                        Quantity =
                            item.ProductQuantity
                    });
            }

            // ==========================================
            // ACTUAL PARCELS
            // ==========================================

            BuildActualParcelsFromEstimate(
                actualShipment,
                shipmentGroup,
                estimateParcels);

            // ==========================================
            // PROVIDER MAPPING
            // ==========================================

            BuildProviderMappings(
                actualShipment,
                first.ShippingResponse);

            orderWarehouse.Shipments.Add(
                actualShipment);
        }

        result.Add(
            orderWarehouse);
    }

    return result;
}

public void BuildProviderMappings(
    OrderWarehouseShipment actualShipment,
    ShippingRateResponse shippingResponse)
{
    if (shippingResponse.Shipments.Count == 0)
        return;

    var provider =
        "EasyPost"; // hoặc shippingCode/provider code từ snapshot

    var shipmentProvider =
        new OrderWarehouseShipmentProvider
        {
            OrderWarehouseShipment =
                actualShipment,

            Provider =
                provider,

            ExternalOrderId =
                shippingResponse.ExternalOrderId
        };

    foreach (var providerShipment
        in shippingResponse.Shipments)
    {
        var parcel =
            actualShipment.Parcels
                .FirstOrDefault();

        if (parcel == null)
            continue;

        var rate =
            shippingResponse.Rates
                .FirstOrDefault();

        shipmentProvider.Parcels.Add(
            new OrderWarehouseShipmentParcelProvider
            {
                ExternalShipmentId =
                    providerShipment.ShipmentId,

                ExternalRateId =
                    rate?.RateId,

                Parcel =
                    parcel
            });
    }

    actualShipment.ProviderMappings.Add(
        shipmentProvider);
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
    await _unitOfWork.SaveChangesAsync();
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
    await _unitOfWork.SaveChangesAsync();
}

//get all orders
public async Task<List<OrderResponseDto>> GetOrdersAsync()
{
    var orders = await _orderRepository.GetAllOrdersAsync();
    return _mapper.Map<List<OrderResponseDto>>(orders);
}

//get all of my current orders
public async Task<List<OrderResponseDto>> GetMyOrdersAsync()
{

    int userId = _currentUserService.UserId;
    var orders = await _orderRepository.GetOrdersByUserIdAsync(userId);
    var item = orders
.SelectMany(x => x.OrderItems)
.First(x => x.ProductVariantID == 9);

    var dto = _mapper.Map<OrderItemResponseDto>(item);

    Console.WriteLine($"Entity ProductID: {item.ProductVariants.ProductID}");
    Console.WriteLine($"DTO ProductId: {dto.ProductId}");
    Console.WriteLine($"DTO ProductName: {dto.ProductName}");
    return _mapper.Map<List<OrderResponseDto>>(orders);

}

//get order by userID
public async Task<List<OrderResponseDto>> GetOrdersByUserIdAsync(int userId)
{
    var userOrders = await _orderRepository.GetOrdersByUserIdAsync(userId);
    return _mapper.Map<List<OrderResponseDto>>(userOrders);
}

public async Task DeleteOrderByIdAsync(int orderId)
{
    int userId = _currentUserService.UserId;
    var order = await _orderRepository.GetByIDAsync(orderId);
    if (order == null) throw new NotFoundException("Không tìm thấy đơn hàng này.");
    if (order.OrderState == OrderStatus.Cancelled) return;
    var payment = await _paymentRepository.GetPaymentByOrderId(orderId);
    if (payment == null) throw new NotFoundException("không tìm thấy thông tin trạng thái thanh toán của đơn hàng (lỗi nghiệp vụ).");
    var orderItems = await _orderItemRepository.GetOrderItemsByOrderIdAsync(orderId);
    if (!orderItems.Any()) throw new NotFoundException("không tìm thấy sản phẩm trong order của khách hàng.");
    if (order.OrderState == OrderStatus.Delivered) throw new BadRequestException("Hàng đã được giao đến bạn, không thể hủy đơn. Nếu hàng có vấn đề, vui lòng yêu cầu trả hàng. Xin cảm ơn khách yêu ạ.");
    if (order.OrderState != OrderStatus.Pending) throw new BadRequestException("Trạng thái đơn hàng đã được xác nhận, vui lòng gửi request cancel cho nhà bán hàng.");
    if (payment.PaymentStatus != PaymentStatus.Pending) throw new BadRequestException("Bạn đã thanh toán đơn hàng, nếu vẫn muốn hủy đơn, vui lòng gửi request cancel.");
    if (order.OrderState == OrderStatus.Pending && payment.PaymentStatus != PaymentStatus.Paid) await DeleteOrderByOrderEntityAsync(order);
}

private async Task<List<int>> GetAvailableWarehousesAsync(List<OrderItemCommand> Items)
{
    var itemIds = Items.Select(x => x.productVariantId).Distinct().ToList();
    var stocks = await _stockRepository.GetAllProductVariantStocks(itemIds);
    if (stocks.Any()) System.Console.WriteLine("Stock có gì ");

    foreach (var warehouseStock in stocks.GroupBy(x => x.WarehouseID))
    {
        foreach (var stock in warehouseStock)
        {
            System.Console.WriteLine($"stock: {stock.ProductVariantID},");
        }
    }
    foreach (var item in Items)
    {
        System.Console.WriteLine($"item: {item.productVariantId}");
    }

    var AvailableWarehouseId = new List<int>();
    System.Console.WriteLine($"stocks");
    foreach (var warehouseStock in stocks.GroupBy(x => x.WarehouseID))
    {
        System.Console.WriteLine($"warehouseStockKey: {warehouseStock.Key}");
        var isAvailable = true;
        foreach (var item in Items)
        {
            System.Console.WriteLine($"stocks{item.productVariantId}- {warehouseStock.FirstOrDefault(x => x.ProductVariantID == item.productVariantId)}");
            var ids = warehouseStock.Select(x => x.ProductVariantID).ToList();
            System.Console.WriteLine($"item: {item.productVariantId}");
            Console.WriteLine("warehouse: " + string.Join(", ", ids));
            var stock = warehouseStock.FirstOrDefault(x => x.ProductVariantID == item.productVariantId);
            if (stock == null) { isAvailable = false; System.Console.WriteLine("hớ hơ"); break; }
            if (stock.OnHand - stock.ReservedQuantity < item.Quantity) { isAvailable = false; break; }
        }
        if (isAvailable) { AvailableWarehouseId.Add(warehouseStock.Key); System.Console.WriteLine("numbat1"); }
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

private async Task AddOrderCoreAsync(
bool orderFromMyCart,
string ReceiverName,
string ReceiverPhone,
string ShippingAddress,
int CountryId,
string? StateProvince,
string? City,
string? PostalCode,
int? ProvinceID,
int? WardID,
int PaymentMethodId,
int ShippingMethodId,
List<OrderItemCommand> Items
)

{

    var CreateOrderCommand = new CreateOrderCommand
    {
        ReceiverName = ReceiverName,
        ReceiverPhone = ReceiverPhone,
        ShippingAddress = ShippingAddress,
        CountryId = CountryId,
        StateProvince = StateProvince,
        City = City,
        PostalCode = PostalCode,
        ProvinceID = ProvinceID,
        WardID = WardID,
        PaymentMethodId = PaymentMethodId,
        ShippingMethodId = ShippingMethodId,
        Items = Items
    };

    await _unitOfWork.BeginTransactionAsync();
    try
    {
        var country = await _countryRepository.GetByIDAsync(CreateOrderCommand.CountryId);
        if (country == null) throw new NotFoundException("Không tìm thấy thông tin tên quốc gia");
        var paymentMethod = await _paymentMethodRepository.GetByIDAsync(CreateOrderCommand.PaymentMethodId);
        if (paymentMethod == null) throw new NotFoundException("phương thức thanh toán không tồn tại.");
        //kiểm tra có hàng nào có số lượng đặt vượt số lượng có sẵn ko
        var unFullFilled = await _inventoryService.isAvailableQuantityFullfillForEachOrderItem(CreateOrderCommand.Items);

        if (unFullFilled.Any())
        {
            throw new BadRequestException($"Số lượng đặt của các mặt hàng có mã [{unFullFilled}] vượt quá số hàng có thể cung cấp của hệ thống");
        }

        if (country.CountryName == "Vietnam")
        {
            var province = await _provinceRepository.GetByIDAsync(CreateOrderCommand.ProvinceID);

            if (province == null)
                throw new BadRequestException("Tỉnh/thành phố không tồn tại.");

            var ward = await _wardRepository.GetByIDAsync(CreateOrderCommand.WardID);

            if (ward == null)
                throw new BadRequestException("Phường/xã không tồn tại.");

            if (!await _wardRepository.IsValidWardAsync(CreateOrderCommand.WardID, CreateOrderCommand.ProvinceID))
                throw new BadRequestException(
                    "Phường/xã không thuộc tỉnh/thành phố đã chọn.");
        }
        else
        {
            if (paymentMethod?.PaymentName == "COD") throw new BadRequestException("Khu vực của bạn không hỗ trợ thanh toán COD, vui lòng chọn phương thức thanh toán khác.");
            if (string.IsNullOrWhiteSpace(CreateOrderCommand.City))
                throw new BadRequestException("Thành phố là bắt buộc.");

            if (string.IsNullOrWhiteSpace(CreateOrderCommand.StateProvince))
                throw new BadRequestException("Thông tin bang/tỉnh là bắt buộc.");

            if (string.IsNullOrWhiteSpace(CreateOrderCommand.PostalCode))
                throw new BadRequestException("Mã bưu chính là bắt buộc.");
        }

        var variantIds = CreateOrderCommand.Items.Select(x => x.productVariantId).Distinct().ToList();
        var notExistedProduct = await _productVartiantRepository.GetNotExistedProductAsync(variantIds);
        if (notExistedProduct.Any()) throw new BadRequestException($"Có các sản phẩm [{string.Join(", ", notExistedProduct)}] " + "không còn được bán hoặc không còn tồn tại.");
        //check các warehouse đủ tồn kho
        var availableStocks = await GetAvailableWarehousesAsync(CreateOrderCommand.Items);
        if (!availableStocks.Any()) throw new BadRequestException("Số lượng hàng tồn trong kho hiện ko đáp ứng đc nhu cầu của bạn.");
        //khi tạo order thì gọi lại hàm xử lý shipping allocation vì trong lúc ở /checkout và lúc đặt order có thể warehouse stock đã thay đổi,gọi trả về rates cả warehouse ứng với từng orderitem để hiển thị item đó lấy từ kho nào
        //trả về shipping rates với warehouse group
        var nearWarehouseId = await GetNearestAvailableWarehouseAsync(availableStocks, CreateOrderCommand.ProvinceID);

        //reserve stock, record inventory transaction của warehouse
        //ghi vô OrderAllocation
        // var orderAllocation = await _orderAllocationRepository.RecordOrderAllocation(nearWarehouseId);
        // if (orderAllocation == null) throw new BadRequestException("lỗi record orderAllocation");
        foreach (var item in CreateOrderCommand.Items)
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
        var userId = _currentUserService.UserId;
        var order = _mapper.Map<Order>(CreateOrderCommand);
        order.UserID = userId;
        var orderItems =
            _mapper.Map<List<OrderItem>>(CreateOrderCommand.Items);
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

        order.ShippingAddress = $"{CreateOrderCommand.ShippingAddress}, {CreateOrderCommand.WardID}, {CreateOrderCommand.ProvinceID}, {CreateOrderCommand.City}, {CreateOrderCommand.PostalCode}, {country.CountryName}";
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
                    PaymentMethodId = CreateOrderCommand.PaymentMethodId,
                    Amount = order.TotalAmount
                });
        if (orderFromMyCart) await _cartService.DeleteAllCartItemsCore();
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
                dto.ProvinceID);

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
public async Task DeleteOrderByOrderEntityAsync(Order order)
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
        if (shipment == null) throw new NotFoundException("shipment này không tồn tại.");
        if (!shipment.Any()) throw new NotFoundException("Không tìm thấy thông tin shipment của đơn hàng này...Lỗi nghiệp vụ!.");
        shipment.ForEach(x => x.ShipmentStatus = ShipmentStatus.Cancelled);
    }
    order.OrderState = OrderStatus.Cancelled;
    var payment = await _paymentRepository.GetPaymentByOrderId(order.OrderID);
    if (payment == null) throw new NotFoundException("Không tìm thấy thoogn tin trang thái thanh toán đơn hàng.");
    await _paymentRepository.DeleteByIdAsync(payment.PaymentId);
    await _unitOfWork.SaveChangesAsync();
}


public async Task ConfirmOrderAsync(int orderId)
{
    var order = await _orderRepository.GetByIDAsync(orderId);
    if (order == null) throw new NotFoundException("Không tìm thấy đơn hàng này.");
    if (order.OrderState != OrderStatus.Pending) throw new BadRequestException("trạng thái đơn hàng phải đang chờ mới có thể xác nhận.");
    System.Console.WriteLine("ohlala");
    var payment = await _paymentRepository.GetPaymentByOrderId(orderId);
    if (payment == null) throw new NotFoundException("không tìm thấy thông tin trạng thái thanh toán của đơn hàng (lỗi nghiệp vụ).");
    System.Console.WriteLine("kiki");
    var paymentMethod = await _paymentMethodRepository.GetByIDAsync(payment.PaymentMethodId);
    if (paymentMethod?.PaymentName != "COD" && payment.PaymentStatus != PaymentStatus.Paid) throw new BadRequestException("đơn hàng phải được thanh toán trước nếu khách hàng chọn thanh toán online.");
    System.Console.WriteLine("sú");
    order.OrderState = OrderStatus.Confirmed;
    var shipmentMethod = await _shipmentMethodRepository.GetByIDAsync(order.ShippingMethodId);
    var shipmentRecord = await _shipmentRepository.AddAsync(new Shipment
    {
        OrderId = orderId,
        ShipmentProviderId = 1,
        ShippingMethodId = order.ShippingMethodId,
        ShipmentStatus = ShipmentStatus.Processing,
        CreatedAt = DateTime.UtcNow
    });
    System.Console.WriteLine("mé");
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
    if (shipments == null) throw new NotFoundException("shipment ko tồn tại.");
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
    var order = await _orderRepository.GetByIdAsync(orderId);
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





    //--------- tạm thời bỏ trạng thái return(return là 1 quy trình khác ko thuộc shipping)


}