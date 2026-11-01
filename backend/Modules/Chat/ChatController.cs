using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController, Authorize, Route("api/chat")]
public sealed class ChatController(ChatService chat) : ControllerBase
{
    [HttpGet("me")]
    public async Task<IActionResult> Mine(CancellationToken ct) => Ok(await chat.MineAsync(ct));
    [HttpGet("me/messages")]
    public async Task<IActionResult> MyMessages([FromQuery] int? beforeId, [FromQuery] int take = 30, CancellationToken ct = default)
    {
        var mine = await chat.MineAsync(ct);
        return Ok(mine == null ? new ChatMessagePage([], null) : await chat.MessagesAsync(mine.Id, beforeId, take, ct));
    }
    [HttpPost("me/messages")]
    public async Task<IActionResult> SendMine([FromForm] ChatSendDto dto, CancellationToken ct) => Ok(await chat.SendMineAsync(dto, ct));
    [HttpGet("conversations/{id:int}")]
    public async Task<IActionResult> Conversation(int id, CancellationToken ct) => Ok(await chat.GetAsync(id, ct));
    [HttpGet("conversations/{id:int}/messages")]
    public async Task<IActionResult> Messages(int id, [FromQuery] int? beforeId, [FromQuery] int take = 30, CancellationToken ct = default)
        => Ok(await chat.MessagesAsync(id, beforeId, take, ct));
    [HttpPost("conversations/{id:int}/read")]
    public async Task<IActionResult> Read(int id, ChatReadDto dto, CancellationToken ct)
    { await chat.ReadAsync(id, dto.MessageId, ct); return NoContent(); }
    [HttpGet("attachments/{id:int}/download")]
    public async Task<IActionResult> Download(int id, CancellationToken ct) => Ok(await chat.DownloadAsync(id, ct));
    [HttpGet("staff/queue")]
    public async Task<IActionResult> Queue([FromQuery] ChatStatus? status, [FromQuery] int? storeId, [FromQuery] int? beforeId,
        [FromQuery] int take = 30, CancellationToken ct = default) => Ok(await chat.QueueAsync(status, storeId, beforeId, take, ct));
    [HttpPost("staff/conversations/{id:int}/claim")]
    public async Task<IActionResult> Claim(int id, CancellationToken ct)
    { await chat.ClaimAsync(id, ct); return NoContent(); }
    [HttpPost("staff/conversations/{id:int}/transfer")]
    public async Task<IActionResult> Transfer(int id, ChatTransferDto dto, CancellationToken ct)
    { await chat.TransferAsync(id, dto, ct); return NoContent(); }
    [HttpPost("staff/conversations/{id:int}/close")]
    public async Task<IActionResult> Close(int id, CancellationToken ct)
    { await chat.CloseAsync(id, ct); return NoContent(); }
    // CH5 b: book a table for the customer (handler only; dine-in store access applies)
    [HttpPost("staff/conversations/{id:int}/reservations")]
    public async Task<IActionResult> BookTable(int id, ChatBookTableDto dto, [FromServices] ChatReservations reservations, CancellationToken ct)
        => StatusCode(201, await reservations.BookAsync(id, dto, ct));
    [HttpPost("staff/conversations/{id:int}/messages")]
    public async Task<IActionResult> SendStaff(int id, [FromForm] ChatSendDto dto, CancellationToken ct) => Ok(await chat.SendStaffAsync(id, dto, ct));
}

[ApiController, Authorize(Roles = "Admin"), Route("api/admin/chat")]
public sealed class ChatAdminController(ChatService chat, ChatPrivacy privacy) : ControllerBase
{
    [HttpGet("grants")]
    public async Task<IActionResult> Grants(CancellationToken ct) => Ok(await chat.GrantsAsync(ct));
    [HttpPost("grants")]
    public async Task<IActionResult> Grant(ChatGrantDto dto, CancellationToken ct) => Ok(await chat.GrantAsync(dto, ct));
    [HttpDelete("grants/{id:int}")]
    public async Task<IActionResult> Revoke(int id, CancellationToken ct)
    { await chat.RevokeAsync(id, ct); return NoContent(); }
    [HttpPut("conversations/{id:int}/block")]
    public async Task<IActionResult> Block(int id, ChatBlockDto dto, CancellationToken ct)
    { await chat.BlockAsync(id, dto, ct); return NoContent(); }
    [HttpGet("schedule")]
    public async Task<IActionResult> Schedule(CancellationToken ct) => Ok(await chat.ScheduleAsync(ct));
    [HttpPut("schedule")]
    public async Task<IActionResult> Schedule(ChatScheduleDto dto, CancellationToken ct)
    { await chat.SetScheduleAsync(dto, ct); return NoContent(); }
    [HttpGet("metrics")]
    public async Task<IActionResult> Metrics([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
        => Ok(await chat.MetricsAsync(from, to, ct));
    [HttpPost("retention/process")]
    public async Task<IActionResult> Retention(CancellationToken ct) => Ok(new { erased = await privacy.ProcessAsync(ct) });
}
