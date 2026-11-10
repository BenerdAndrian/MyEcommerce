using System.Security.Claims;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
//Get api/Order (admin)
//Get api/me/Order
//Get/api/Order/userId : get order by userId
//Post api/Order
//Patch api/Order/orderId/orderStatus/
//put api/Order/orderId
//delete api/Order/orderId : hủy order
// POST /admin/orders/123/confirm
// POST /admin/orders/123/cancel
// POST /admin/orders/123/ship
// POST /admin/orders/123/deliver
public class OrderController : ControllerBase
{
    private readonly IOrderService _OrderService;
    private readonly IOrderItemLifecycleService _orderItemLifecycleService;

    public OrderController(
        IOrderService OrderService,
        IOrderItemLifecycleService orderItemLifecycleService)
    {
        _OrderService = OrderService;
        _orderItemLifecycleService = orderItemLifecycleService;
    }

    // Khách đổi địa chỉ giao (chọn địa chỉ đã lưu) trước khi admin xác nhận đơn.
    // Trả tổng tiền mới và URL thanh toán mới (VNPay, chưa thanh toán).
    [Authorize(Roles = "Customer")]
    [HttpPut("{orderId:int}/shipping-address/{userAddressId:int}")]
    [ProducesResponseType<PlaceOrderResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangeShippingAddressAsync(int orderId, int userAddressId)
    {
        return Ok(await _OrderService.ChangeShippingAddressAsync(orderId, userAddressId));
    }

    // Khách xác nhận đã nhận và hài lòng với 1 sản phẩm: không còn trả/đổi được,
    // lượt promotion áp lên sản phẩm được chốt khi mọi sản phẩm liên quan đã chốt
    [Authorize(Roles = "Customer")]
    [HttpPost("{orderId:int}/items/{orderItemId:int}/confirm-receipt")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ConfirmReceiptAsync(int orderId, int orderItemId)
    {
        await _orderItemLifecycleService.ConfirmReceiptAsync(orderId, orderItemId);
        return NoContent();
    }

    // Khách xác nhận đã nhận cả đơn (sau khi carrier báo giao xong). Gửi lại không lỗi.
    // Trả về trạng thái đơn sau xác nhận: CustomerReceived, hoặc Completed nếu mọi item đã chốt.
    [Authorize(Roles = "Customer")]
    [HttpPost("{orderId:int}/confirm-received")]
    [ProducesResponseType<OrderReceivedDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfirmOrderReceivedAsync(int orderId)
    {
        var status = await _orderItemLifecycleService.ConfirmOrderReceivedAsync(orderId);
        return Ok(new OrderReceivedDto(orderId, status));
    }
    // Đặt hàng từ checkout session của user hiện tại
    [Authorize(Roles = "Customer")]
    [HttpPost]
    [ProducesResponseType<PlaceOrderResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PlaceOrderAsync([FromBody] PlaceOrderRequestDto dto)
    {
        var result = await _OrderService.PlaceOrderAsync(dto.CheckoutSessionId);
        return Ok(result);
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    [ProducesResponseType<PagedResult<OrderResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrderesAsync([FromQuery] OrderQueryDto request)
    {
        // Phân trang (s15): { items, totalItems, currentPage, pageSize, totalPages }
        return Ok(await _OrderService.GetOrdersAsync(request));
    }

    [Authorize(Roles = "Customer")]
    [HttpGet("me")]
    [ProducesResponseType<List<OrderResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyOrdersAsync()
    {
        var Orderes = await _OrderService.GetMyOrdersAsync();
        return Ok(Orderes);
    }

    // Chi tiết 1 đơn của khách (item + ảnh, thanh toán, shipment + mã vận đơn)
    [Authorize(Roles = "Customer")]
    [HttpGet("me/{orderId:int}")]
    [ProducesResponseType(typeof(OrderDetailDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyOrderDetailAsync(int orderId)
    {
        return Ok(await _OrderService.GetMyOrderDetailAsync(orderId));
    }

    // s15r: khách sửa ghi chú khi đơn còn chờ xác nhận: { note, items: [{ orderItemId, note }] }
    // note thay ghi chú cả đơn (null/rỗng = xóa); items chỉ đổi các dòng được gửi. Đơn của người khác 404.
    [Authorize(Roles = "Customer")]
    [HttpPut("me/{orderId:int}/notes")]
    [ProducesResponseType<OrderDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateMyOrderNotesAsync(int orderId, UpdateOrderNotesRequest request)
    {
        return Ok(await _OrderService.UpdateMyOrderNotesAsync(orderId, request));
    }

    // Admin xem chi tiết một đơn bất kỳ (trước chỉ có danh sách + đơn theo user; chi tiết chỉ khách xem được)
    [Authorize(Roles = "Admin")]
    [HttpGet("/api/admin/orders/{orderId:int}")]
    [ProducesResponseType(typeof(OrderDetailDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrderDetailAsync(int orderId) => Ok(await _OrderService.GetOrderDetailAsync(orderId));

    [Authorize(Roles = "Admin")]
    [HttpGet("{userId}")]
    [ProducesResponseType<List<OrderResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrdersByUserIdAsync(int userId)
    {
        var Orderes = await _OrderService.GetOrdersByUserIdAsync(userId);
        return Ok(Orderes);
    }


    [Authorize(Roles = "Admin")]
    [HttpPost("{orderId}/Confirmed")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfirmOrderAsync(int orderId)
    {
        await _OrderService.ConfirmOrderAsync(orderId);
        return Ok();
    }


    // [Authorize(Roles = "Admin")]
    // [HttpPost("{orderId}/Canceled")]
    // public async Task<IActionResult> CancelOrderAsync(int orderId)
    // {
    //     await _OrderService.CancelOrderAsync(orderId);
    //     return Ok();
    // }

    // [Authorize(Roles = "Admin")]
    // [HttpPost("{orderId}/Returned")]
    // public async Task<IActionResult> ReturnOrderAsync(int orderId)
    // {
    //     await _OrderService.ReturnOrderAsync(orderId);
    //     return Ok();
    // }

    [Authorize(Roles = "Customer")]
    [HttpPut("{orderId}")]

    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateOrderByIdAsync(int orderId, UpdateOrderDto dto)
    {
        await _OrderService.UpdateOrderByIdAsync(orderId, dto);
        return Ok("Cập nhật order thành công.");
    }

    [Authorize(Roles = "Customer")]
    [HttpDelete("{orderId}")]

    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteOrderByIdAsync(int orderId)
    {
        await _OrderService.DeleteOrderByIdAsync(orderId);
        return NoContent();
    }

    [Authorize(Roles = "Customer")]
    [HttpDelete("order/{orderId}/{orderItemId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteOrderItemByOrderItemIdAsync(int orderId, int orderItemId)
    {
        await _OrderService.DeleteOrderItemByOrderItemIdAsync(orderId, orderItemId);
        return NoContent();
    }
    [Authorize(Roles = "Customer")]
    [HttpPut("order/{orderId}/{orderItemId}/{quantity}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateOrderItemQuantityByOrderItemIdAsync(int orderId, int orderItemId, int quantity)
    {
        await _OrderService.UpdateOrderItemQuantityByOrderItemIdAsync(orderId, orderItemId, quantity);
        return Ok();
    }


}

// Trạng thái đơn sau khi khách xác nhận đã nhận hàng
public sealed record OrderReceivedDto(int OrderId, OrderFulfillmentStatus OrderFulfillmentStatus);
