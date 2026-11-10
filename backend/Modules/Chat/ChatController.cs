using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController, Authorize, Route("api/chat")]
public sealed class ChatController(ChatService chat) : ControllerBase
{
    [HttpGet("me")]
    [ProducesResponseType<ChatConversationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Mine(CancellationToken ct) => Ok(await chat.MineAsync(ct));
    [HttpGet("me/messages")]
    [ProducesResponseType<ChatMessagePage>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MyMessages([FromQuery] int? beforeId, [FromQuery] int take = 30, CancellationToken ct = default)
    {
        var mine = await chat.MineAsync(ct);
        return Ok(mine == null ? new ChatMessagePage([], null) : await chat.MessagesAsync(mine.Id, beforeId, take, ct));
    }
    [HttpPost("me/messages")]
    [ProducesResponseType<ChatMessageDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SendMine([FromForm] ChatSendDto dto, CancellationToken ct) => Ok(await chat.SendMineAsync(dto, ct));
    [HttpGet("conversations/{id:int}")]
    [ProducesResponseType<ChatConversationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Conversation(int id, CancellationToken ct) => Ok(await chat.GetAsync(id, ct));
    [HttpGet("conversations/{id:int}/messages")]
    [ProducesResponseType<ChatMessagePage>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Messages(int id, [FromQuery] int? beforeId, [FromQuery] int take = 30, CancellationToken ct = default)
        => Ok(await chat.MessagesAsync(id, beforeId, take, ct));
    [HttpPost("conversations/{id:int}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Read(int id, ChatReadDto dto, CancellationToken ct)
    { await chat.ReadAsync(id, dto.MessageId, ct); return NoContent(); }
    [HttpGet("attachments/{id:int}/download")]
    [ProducesResponseType<ChatDownloadLinkDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Download(int id, CancellationToken ct) => Ok(await chat.DownloadAsync(id, ct));
    [HttpGet("staff/queue")]
    [ProducesResponseType<List<ChatConversationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Queue([FromQuery] ChatStatus? status, [FromQuery] int? storeId, [FromQuery] int? beforeId,
        [FromQuery] int take = 30, CancellationToken ct = default) => Ok(await chat.QueueAsync(status, storeId, beforeId, take, ct));
    [HttpPost("staff/conversations/{id:int}/claim")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Claim(int id, CancellationToken ct)
    { await chat.ClaimAsync(id, ct); return NoContent(); }
    [HttpPost("staff/conversations/{id:int}/transfer")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Transfer(int id, ChatTransferDto dto, CancellationToken ct)
    { await chat.TransferAsync(id, dto, ct); return NoContent(); }
    [HttpPost("staff/conversations/{id:int}/close")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Close(int id, CancellationToken ct)
    { await chat.CloseAsync(id, ct); return NoContent(); }
    [HttpPost("staff/conversations/{id:int}/messages")]
    [ProducesResponseType<ChatMessageDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SendStaff(int id, [FromForm] ChatSendDto dto, CancellationToken ct) => Ok(await chat.SendStaffAsync(id, dto, ct));
}

[ApiController, Authorize(Roles = "Admin"), Route("api/admin/chat")]
public sealed class ChatAdminController(ChatService chat, ChatPrivacy privacy) : ControllerBase
{
    [HttpGet("grants")]
    [ProducesResponseType<List<ChatGrantRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Grants(CancellationToken ct) => Ok(await chat.GrantsAsync(ct));
    [HttpPost("grants")]
    [ProducesResponseType<ChatGrant>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Grant(ChatGrantDto dto, CancellationToken ct) => Ok(await chat.GrantAsync(dto, ct));
    [HttpDelete("grants/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Revoke(int id, CancellationToken ct)
    { await chat.RevokeAsync(id, ct); return NoContent(); }
    [HttpPut("conversations/{id:int}/block")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Block(int id, ChatBlockDto dto, CancellationToken ct)
    { await chat.BlockAsync(id, dto, ct); return NoContent(); }
    [HttpGet("schedule")]
    [ProducesResponseType<ChatScheduleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Schedule(CancellationToken ct) => Ok(await chat.ScheduleAsync(ct));
    [HttpPut("schedule")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Schedule(ChatScheduleDto dto, CancellationToken ct)
    { await chat.SetScheduleAsync(dto, ct); return NoContent(); }
    [HttpGet("metrics")]
    [ProducesResponseType<ChatMetricsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Metrics([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
        => Ok(await chat.MetricsAsync(from, to, ct));
    [HttpPost("retention/process")]
    [ProducesResponseType<ChatRetentionRunDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Retention(CancellationToken ct) => Ok(new ChatRetentionRunDto(await privacy.ProcessAsync(ct)));
}
