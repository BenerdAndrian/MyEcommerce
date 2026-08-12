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
//put api/Order/orderId
//delete api/Order/orderId : hủy order
public class OrderController : ControllerBase
{
    private readonly IOrderService _OrderService;

    public OrderController(IOrderService OrderService)
    {
        _OrderService = OrderService;
    }
    
    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> GetOrderesAsync()
    {
        var Orderes = await _OrderService.GetOrdersAsync(); //lấy mọi order của mọi user hiện tại
        return Ok(Orderes);
    }


    [HttpGet("me")]
    public async Task<IActionResult> GetMyOrdersAsync()
    {
        var Orderes = await _OrderService.GetMyOrdersAsync();
        return Ok(Orderes);
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("userId")]
    public async Task<IActionResult> GetOrdersByUserIdAsync(int userId)
    {
        var Orderes = await _OrderService.GetOrdersByUserIdAsync(userId);
        return Ok(Orderes);
    }
    
    [HttpPost]
    public async Task<IActionResult> AddOrderAsync(CreateOrderDto dto)
    {
        await _OrderService.AddOrderAsync(dto);
        return Ok();
    }

    
    [HttpPut("orderId")]

    public async Task<IActionResult> UpdateOrderByIdAsync(int orderId,UpdateOrderDto dto)
    {
        await _OrderService.UpdateOrderByIdAsync(orderId,dto);
        return Ok("Cập nhật order thành công.");
    }

    
    [HttpDelete("orderId")]

    public async Task<IActionResult> DeleteOrderByIdAsync(int orderId)
    {
        await _OrderService.DeleteOrderByIdAsync(orderId);
        return NoContent();
    }


   
}