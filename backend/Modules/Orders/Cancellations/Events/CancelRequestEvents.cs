using Microsoft.EntityFrameworkCore.ChangeTracking;

// Khách gửi yêu cầu hủy cần admin xử lý (đơn đã có label). Hủy ngay (chưa có label) chỉ phát OrderStatusChanged.
public sealed record CancelRequestSubmitted(int CancelRequestId, int OrderId, int UserId) : DomainEvent;

public sealed record CancelRequestStateChanged(
    int CancelRequestId,
    int OrderId,
    int UserId,
    CancellationRequestStates From,
    CancellationRequestStates To) : DomainEvent;

public sealed class CancelRequestChangeEventSource : IEntityChangeEventSource
{
    public IEnumerable<DomainEvent> Collect(IEnumerable<EntityEntry> modifiedEntries)
    {
        foreach (var entry in modifiedEntries)
        {
            if (entry.Entity is not es.CancellationRequest request)
                continue;

            if (EntityChanges.Changed<CancellationRequestStates>(entry, nameof(es.CancellationRequest.CancellationRequestState), out var from))
            {
                yield return new CancelRequestStateChanged(
                    request.Id, request.OrderId, request.UserID, from, request.CancellationRequestState);
            }
        }
    }
}
