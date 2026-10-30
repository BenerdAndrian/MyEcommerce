using Microsoft.EntityFrameworkCore;

// Nhận hàng theo đợt (phiếu nhập) + phần giao dư + "đang về"
public partial class PurchaseOrderService
{
    // Danh sách PO chờ nhận của các kho người dùng được xem (Admin: mọi kho, có giá; Warehouse: kho được gán, không giá)
    public async Task<PagedResult<PurchaseOrderDto>> QueryForReceivingAsync(PurchaseOrderQueryDto query, CancellationToken cancellationToken = default)
    {
        var q = db.Set<PurchaseOrder>().AsNoTracking()
            .Where(x => x.Status == PurchaseOrderStatus.Issued || x.Status == PurchaseOrderStatus.PartiallyReceived);

        var viewable = await warehouseScope.ViewableWarehouseIdsAsync(cancellationToken);
        if (viewable != null)
            q = q.Where(x => viewable.Contains(x.WarehouseId));

        return await PageAsync(q, query, includePrices: IsAdmin, cancellationToken);
    }

    public async Task<PurchaseOrderDto> GetForReceivingAsync(int id, CancellationToken cancellationToken = default)
    {
        var po = await LoadAsync(id, tracked: false, cancellationToken);
        if (po.Status == PurchaseOrderStatus.Draft)
            throw new NotFoundException("Không tìm thấy PO.");   // nháp chưa phải việc của kho
        await warehouseScope.EnsureAsync(po.WarehouseId, WarehouseAccess.View, cancellationToken);
        return ToDto(po, includePrices: IsAdmin);
    }

    // Phiếu nhập 1 đợt giao: đạt trong số còn được nhận → vào kho ngay (InventoryService, nguồn PurchaseOrder);
    // loại → ghi nhận, không vào kho; đạt vượt số đặt → chờ Admin duyệt (quyết định 3). Một transaction.
    public async Task<GoodsReceiptDto> CreateReceiptAsync(int id, CreateGoodsReceiptDto dto, CancellationToken cancellationToken = default)
    {
        var po = await LoadAsync(id, tracked: true, cancellationToken);
        await EnsureCanReceiveAsync(po, cancellationToken);

        // ⚙️ Idempotency: gửi lại cùng khóa → phiếu đã tạo, không nhập kho lần 2
        var key = string.IsNullOrWhiteSpace(dto.IdempotencyKey) ? null : dto.IdempotencyKey.Trim();
        if (key != null && po.Receipts.FirstOrDefault(x => x.IdempotencyKey == key) is { } existing)
            return ToDto(existing);

        if (!PurchaseOrderRules.IsOpenForReceiving(po.Status))
            throw new BadRequestException("PO không ở trạng thái chờ nhận hàng.");

        var inputs = dto.Lines ?? [];
        if (inputs.Count == 0 || inputs.All(x => x.DeliveredQty == 0))
            throw new BadRequestException("Phiếu nhập cần ít nhất một dòng có số lượng giao.");
        // Dòng gửi bằng mã quét → id dòng PO (P4)
        foreach (var input in inputs.Where(x => x.PurchaseOrderLineId == 0))
            input.PurchaseOrderLineId = (await LineForCodeAsync(po, input.Code, cancellationToken)).Id;
        if (inputs.GroupBy(x => x.PurchaseOrderLineId).Any(g => g.Count() > 1))
            throw new BadRequestException("Mỗi dòng PO chỉ xuất hiện một lần trong phiếu nhập.");

        var now = Now;
        var receipt = new GoodsReceipt
        {
            PurchaseOrderId = po.Id,
            Number = po.Receipts.Count == 0 ? 1 : po.Receipts.Max(x => x.Number) + 1,
            IdempotencyKey = key,
            DeliveryNoteNo = string.IsNullOrWhiteSpace(dto.DeliveryNoteNo) ? null : dto.DeliveryNoteNo.Trim(),
            Note = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim(),
            ReceivedByUserId = currentUser.UserId,
            ReceivedAt = now,
            CreatedAt = now
        };

        foreach (var input in inputs.Where(x => x.DeliveredQty > 0))
        {
            var line = po.Lines.FirstOrDefault(x => x.Id == input.PurchaseOrderLineId)
                ?? throw new BadRequestException($"Dòng {input.PurchaseOrderLineId} không thuộc PO này.");
            // s15k: hàng bị loại cần lý do — chọn mẫu (ReasonPurpose.ReceiptLineReject) hoặc tự nhập
            var rejectReason = input.RejectedQty > 0
                ? await reasons.ResolveAsync(ReasonPurpose.ReceiptLineReject, new ReasonInput(input.RejectReasonTemplateId, input.RejectReason), required: false)
                    ?? throw new BadRequestException("Hàng bị loại cần ghi lý do (hỏng, sai mẫu…).")
                : null;

            var split = PurchaseOrderRules.SplitDelivery(line.OrderedQty, line.ReceivedQty, input.DeliveredQty, input.RejectedQty);
            line.ReceivedQty += split.Accepted;
            line.RejectedQty += input.RejectedQty;

            receipt.Lines.Add(new GoodsReceiptLine
            {
                PurchaseOrderLineId = line.Id,
                PurchaseOrderLine = line,
                DeliveredQty = input.DeliveredQty,
                AcceptedQty = split.Accepted,
                RejectedQty = input.RejectedQty,
                RejectReason = rejectReason,
                ExcessQty = split.Excess,
                ExcessStatus = split.Excess > 0 ? ExcessStatus.Pending : ExcessStatus.None,
                ExpiresAt = input.ExpiresAt
            });
        }

        po.Receipts.Add(receipt);
        po.Status = PurchaseOrderRules.StatusAfterReceipt(po.Lines);
        Touch(po);

        await unitOfWork.BeginTransactionAsync();
        try
        {
            // Version (ConcurrencyCheck): phiếu khác vừa ghi cùng PO → 409, không nhận vượt số đặt
            await db.SaveChangesAsync(cancellationToken);

            foreach (var line in receipt.Lines.Where(x => x.AcceptedQty > 0))
                await PostToStockAsync(po, receipt, line, line.AcceptedQty);

            await unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return ToDto(receipt);
    }

    public async Task<PurchaseOrderLineDto> FindLineByCodeAsync(int id, string? code, CancellationToken cancellationToken = default)
    {
        var po = await LoadAsync(id, tracked: false, cancellationToken);
        if (po.Status == PurchaseOrderStatus.Draft)
            throw new NotFoundException("Không tìm thấy PO.");
        await warehouseScope.EnsureAsync(po.WarehouseId, WarehouseAccess.View, cancellationToken);

        var line = await LineForCodeAsync(po, code, cancellationToken);
        return ToDto(po, includePrices: IsAdmin).Lines.Single(x => x.LineId == line.Id);
    }

    private async Task<PurchaseOrderLine> LineForCodeAsync(PurchaseOrder po, string? code, CancellationToken cancellationToken)
    {
        if (BarcodeRules.Normalize(code) == null)
            throw new BadRequestException("Dòng phiếu nhập cần id dòng PO hoặc mã quét.");
        var resolved = await variantLookup.ResolveAsync(code, cancellationToken);
        return PurchaseOrderRules.LineForCode(po.Lines, code, resolved?.VariantId);
    }

    // Admin quyết định phần giao dư: duyệt ngoại lệ (vào kho, ghi người/lý do) hoặc từ chối (trả lại đối tác).
    // Điều chỉnh PO trước (ChangeOrderedQtyAsync) rồi duyệt cũng là một cách (lý do ghi "đã điều chỉnh PO").
    public async Task<PurchaseOrderDto> DecideExcessAsync(int receiptLineId, bool approve, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new BadRequestException("Cần nhập lý do.");

        var poId = await db.Set<GoodsReceiptLine>().Where(x => x.Id == receiptLineId).Select(x => (int?)x.GoodsReceipt.PurchaseOrderId)
                       .FirstOrDefaultAsync(cancellationToken)
                   ?? throw new NotFoundException("Không tìm thấy dòng phiếu nhập.");
        var po = await LoadAsync(poId, tracked: true, cancellationToken);
        var receipt = po.Receipts.Single(x => x.Lines.Any(l => l.Id == receiptLineId));
        var line = receipt.Lines.Single(x => x.Id == receiptLineId);

        if (line.ExcessStatus != ExcessStatus.Pending)
            throw new BadRequestException("Dòng này không có phần giao dư chờ duyệt.");
        if (po.Status is PurchaseOrderStatus.Cancelled or PurchaseOrderStatus.ClosedShort)
            throw new BadRequestException("PO đã đóng.");

        line.ExcessStatus = approve ? ExcessStatus.Approved : ExcessStatus.Rejected;
        line.ExcessDecidedByUserId = currentUser.UserId;
        line.ExcessDecidedAt = Now;
        line.ExcessDecisionReason = reason.Trim();
        if (approve)
            line.PurchaseOrderLine.ReceivedQty += line.ExcessQty;
        po.Status = PurchaseOrderRules.StatusAfterReceipt(po.Lines);
        Touch(po);

        await unitOfWork.BeginTransactionAsync();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            if (approve)
                await PostToStockAsync(po, receipt, line, line.ExcessQty);
            await unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return await GetAsync(po.Id, cancellationToken);
    }

    // "Đang về" = đặt − đã nhận của PO đang mở; không nằm trong Stock (tồn chỉ là hàng thật trong kho)
    public async Task<List<IncomingStockDto>> GetIncomingAsync(int? productVariantId, CancellationToken cancellationToken = default)
    {
        var q = db.Set<PurchaseOrderLine>().AsNoTracking()
            .Where(x => x.PurchaseOrder.Status == PurchaseOrderStatus.Issued || x.PurchaseOrder.Status == PurchaseOrderStatus.PartiallyReceived)
            .Where(x => x.OrderedQty > x.ReceivedQty);
        if (productVariantId is { } variantId)
            q = q.Where(x => x.ProductVariantId == variantId);

        var viewable = await warehouseScope.ViewableWarehouseIdsAsync(cancellationToken);
        if (viewable != null)
            q = q.Where(x => viewable.Contains(x.PurchaseOrder.WarehouseId));

        var rows = await q
            .Select(x => new { x.ProductVariantId, x.PurchaseOrder.WarehouseId, Qty = x.OrderedQty - x.ReceivedQty, x.PurchaseOrder.ExpectedAt })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(x => new { x.ProductVariantId, x.WarehouseId })
            .Select(g => new IncomingStockDto
            {
                ProductVariantId = g.Key.ProductVariantId,
                WarehouseId = g.Key.WarehouseId,
                IncomingQty = g.Sum(x => x.Qty),
                EarliestExpectedAt = g.Min(x => x.ExpectedAt)
            })
            .OrderBy(x => x.ProductVariantId).ThenBy(x => x.WarehouseId)
            .ToList();
    }

    // Quyết định 4: Admin nhận được; Warehouse chỉ ở kho nhận của PO (quyền vận hành kho)
    private async Task EnsureCanReceiveAsync(PurchaseOrder po, CancellationToken cancellationToken)
    {
        if (IsAdmin)
            return;
        await warehouseScope.EnsureAsync(po.WarehouseId, WarehouseAccess.Operate, cancellationToken);
    }

    // Một nơi cộng tồn: InventoryService.ReceiveStockAsync (ghi InventoryTransaction nguồn PurchaseOrder + dòng phiếu nhập)
    private Task PostToStockAsync(PurchaseOrder po, GoodsReceipt receipt, GoodsReceiptLine line, int quantity) =>
        inventory.ReceiveStockAsync(new ReceiveInventoryDto
        {
            ProductVariantID = line.PurchaseOrderLine.ProductVariantId,
            WarehouseID = po.WarehouseId,
            ReceivedProductQuantity = quantity,
            SourceType = InventorySourceType.PurchaseOrder,
            GoodsReceiptLineId = line.Id,
            UnitCost = PurchaseOrderRules.LandedUnitCost(po, line.PurchaseOrderLine),
            Note = $"{po.Code} đợt {receipt.Number}",
            ExpiresAt = line.ExpiresAt
        });
}
