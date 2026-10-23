using es;

// s15r: khách sửa ghi chú đơn / dòng hàng khi Admin chưa xác nhận (OrderNoteRules)
public partial class OrderService
{
    public async Task<OrderDetailDto> UpdateMyOrderNotesAsync(int orderId, UpdateOrderNotesRequest request)
    {
        // Chuẩn hóa + kiểm tra trước khi đọc DB (400 không phụ thuộc trạng thái đơn)
        var orderNote = OrderNoteRules.NormalizeOrderNote(request.Note);
        var itemRequests = request.Items ?? [];

        if (itemRequests.GroupBy(x => x.OrderItemId).Any(g => g.Count() > 1))
            throw new BadRequestException("Mỗi dòng hàng chỉ được gửi một ghi chú.");

        var itemNotes = itemRequests.ToDictionary(x => x.OrderItemId, x => OrderNoteRules.NormalizeItemNote(x.Note));

        var order = await _orderRepository.GetByIdWithItemsAsync(orderId);

        // Đơn của người khác: 404 như đơn không tồn tại
        if (order == null || order.UserID != _currentUserService.UserId)
            throw new NotFoundException("Không tìm thấy đơn hàng này.");

        foreach (var (orderItemId, _) in itemNotes)
        {
            var item = order.OrderItems.FirstOrDefault(x => x.Id == orderItemId)
                ?? throw new BadRequestException($"Dòng hàng {orderItemId} không thuộc đơn này.");

            if (item.IsFreeLine)
                throw new BadRequestException("Không thể ghi chú cho quà tặng / vật tư đi kèm.");
        }

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            // Khóa đơn rồi đọc lại trạng thái: Admin vừa xác nhận thì không sửa nữa (kho có thể đã đóng gói theo ghi chú cũ)
            var locked = await _orderRepository.LockOrderForUpdateAsync(order.Id);

            if (locked == null || !OrderNoteRules.CanEdit(locked.Status))
            {
                throw new BadRequestException(
                    "Đơn hàng đã được xác nhận, không thể sửa ghi chú.");
            }

            order.CustomerNote = orderNote;

            foreach (var item in order.OrderItems.Where(x => itemNotes.ContainsKey(x.Id)))
                item.CustomerNote = itemNotes[item.Id];

            order.UpdatedAt = DateTime.UtcNow;

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return await GetMyOrderDetailAsync(orderId);
    }
}
