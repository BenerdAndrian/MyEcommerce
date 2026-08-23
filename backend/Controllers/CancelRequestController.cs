using System.Security.Claims;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]

public class CancelRequestController : ControllerBase
{
    private readonly ICancelRequestService _CancelRequestService;

    public CancelRequestController(ICancelRequestService CancelRequestService)
    {
        _CancelRequestService = CancelRequestService;
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> GetCancelRequestesAsync()
    {
        var CancelRequestes = await _CancelRequestService.GetAllCancelRequestAsync(); //lấy mọi CancelRequest của mọi user hiện tại
        return Ok(CancelRequestes);
    }

    [Authorize(Roles = "Customer")]
    [HttpGet("me")]
    public async Task<IActionResult> GetMyCancelRequestsAsync()
    {
        var CancelRequestes = await _CancelRequestService.GetMyCancelRequests();
        return Ok(CancelRequestes);
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{userId}")]
    public async Task<IActionResult> GetCancelRequestsByUserIdAsync(int userId)
    {
        var CancelRequestes = await _CancelRequestService.GetAllCancelRequestByUserIdAsync(userId);
        return Ok(CancelRequestes);
    }
    
    [Authorize(Roles = "Customer")]
    [HttpPost("{orderId}/request")]
    public async Task<IActionResult> CreateCancelRequestAsync(int orderId,CancelOrderRequestDto dto)
    {
        await _CancelRequestService.CancelOrderRequestAsync(orderId,dto);
        return Ok();
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("{CancelRequestId}/Approve")]
    public async Task<IActionResult> ApproveCancelRequestAsync(int CancelRequestId)
    {
        await _CancelRequestService.ApproveCancelRequest(CancelRequestId);
        return Ok();
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("{CancelRequestId}/decline")]
    public async Task<IActionResult> DeclineCancelRequestAsync(int CancelRequestId)
    {
        await _CancelRequestService.RejectCancelRequest(CancelRequestId);
        return Ok();
    }


}