using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;

// CH5 b: the conversation's handler books a table for the customer. Dine-in rules (store access, tables, schedule,
// idempotency) stay in IDineInReservationService; chat only adds a Staff message with the reservation as its context.
public sealed class ChatReservations(ChatService chat, IDineInReservationService reservations)
{
    public async Task<ChatReservationResult> BookAsync(int conversationId, ChatBookTableDto dto, CancellationToken ct = default)
    {
        // Check before creating anything: a non-handler must not leave a reservation behind.
        var c = await chat.HandledAsync(conversationId, ct);
        var storeId = dto.StoreId ?? c.StoreId ?? throw new BadRequestException("Chọn cửa hàng nhận đặt bàn.");
        var reservation = await reservations.CreateForCustomerAsync(storeId, c.CustomerUserId!.Value, new CreateDineInReservationDto
        {
            IdempotencyKey = dto.IdempotencyKey, GuestName = dto.GuestName ?? "", Phone = dto.Phone ?? "",
            Guests = dto.Guests, StartsAt = dto.StartsAt, Note = dto.Note
        }, ct);
        // ⚙️ Not one transaction across modules: a retry with the same IdempotencyKey replays the reservation and the
        // message key is derived from it, so a failed message is completed by the retry, never duplicated.
        var message = await chat.SendStaffAsync(conversationId, new ChatSendDto
        {
            ClientKey = ChatReservationRules.MessageKey(reservation.ReservationId), Text = ChatReservationRules.Text(reservation),
            ContextKind = ChatContextKind.Reservation, ContextId = reservation.ReservationId
        }, ct);
        return new(reservation, message);
    }
}

public static class ChatReservationRules
{
    public static Guid MessageKey(int reservationId) =>
        new(MD5.HashData(Encoding.UTF8.GetBytes($"chat-reservation:{reservationId}")));

    // No local time in the text (the client renders the reservation card from the context in the viewer's zone).
    public static string Text(DineInReservationDto r) => $"Đã tạo yêu cầu đặt bàn #{r.ReservationId} cho {r.Guests} khách. Cửa hàng sẽ xác nhận bàn.";
}

public class ChatBookTableDto
{
    // Null = the conversation's store queue.
    public int? StoreId { get; set; }
    [Required, StringLength(64)] public string IdempotencyKey { get; set; } = "";
    // Blank = the customer's account name / phone.
    [StringLength(100)] public string? GuestName { get; set; }
    [StringLength(20)] public string? Phone { get; set; }
    public int Guests { get; set; } = 1;
    public DateTime StartsAt { get; set; }
    [StringLength(500)] public string? Note { get; set; }
}

public record ChatReservationResult(DineInReservationDto Reservation, ChatMessageDto Message);
