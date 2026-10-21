using Microsoft.EntityFrameworkCore;

// P3a: ghi nhận thanh toán cho đối tác (cọc / một phần / tất toán / đối tác hoàn lại) + công nợ phải trả.
// Không tích hợp thanh toán (quyết định user): tiền chuyển ngoài hệ thống, Admin ghi lại để đối chiếu.
public partial class PurchaseOrderService
{
    public async Task<PurchaseOrderDto> RecordPaymentAsync(int id, PartnerPaymentInputDto dto, CancellationToken cancellationToken = default)
    {
        var po = await LoadAsync(id, tracked: true, cancellationToken);

        if (dto.Amount <= 0)
            throw new BadRequestException("Số tiền phải lớn hơn 0.");
        if (po.Status == PurchaseOrderStatus.Draft)
            throw new BadRequestException("PO nháp chưa chốt, chưa ghi nhận thanh toán.");
        if (po.Status == PurchaseOrderStatus.Cancelled && dto.Kind != PartnerPaymentKind.Refund)
            throw new BadRequestException("PO đã hủy chỉ ghi nhận khoản đối tác hoàn lại.");
        var paidAt = dto.PaidAt ?? Now;
        if (paidAt > Now.AddMinutes(5))
            throw new BadRequestException("Ngày thanh toán không được ở tương lai.");

        po.Payments.Add(new PartnerPayment
        {
            PurchaseOrderId = po.Id,
            Kind = dto.Kind,
            Amount = Math.Round(dto.Amount, CurrencyPrecision.GetDecimals(po.Currency), MidpointRounding.AwayFromZero),
            PaidAt = paidAt,
            Method = Clean(dto.Method),
            Reference = Clean(dto.Reference),
            Note = Clean(dto.Note),
            CreatedByUserId = currentUser.UserId,
            CreatedAt = Now
        });
        Touch(po);

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    // Ghi nhầm: hủy có lý do (giữ dấu vết), không xóa / sửa số tiền
    public async Task<PurchaseOrderDto> VoidPaymentAsync(int paymentId, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new BadRequestException("Cần nhập lý do.");

        var poId = await db.Set<PartnerPayment>().Where(x => x.Id == paymentId).Select(x => (int?)x.PurchaseOrderId).FirstOrDefaultAsync(cancellationToken)
                   ?? throw new NotFoundException("Không tìm thấy khoản thanh toán.");
        var po = await LoadAsync(poId, tracked: true, cancellationToken);
        var payment = po.Payments.Single(x => x.Id == paymentId);
        if (payment.VoidedAt != null)
            throw new BadRequestException("Khoản thanh toán đã bị hủy.");

        payment.VoidedAt = Now;
        payment.VoidedByUserId = currentUser.UserId;
        payment.VoidReason = reason.Trim();
        Touch(po);

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(poId, cancellationToken);
    }

    public async Task<PartnerPayablesDto> GetPartnerPayablesAsync(int partnerId, CancellationToken cancellationToken = default)
    {
        var partner = await db.Set<Partner>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == partnerId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy đối tác.");

        var orders = await db.Set<PurchaseOrder>().AsNoTracking()
            .Where(x => x.PartnerId == partnerId && x.Status != PurchaseOrderStatus.Draft)
            .Include(x => x.Lines)
            .Include(x => x.Payments)
            .AsSplitQuery()
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        var rows = orders.Select(po =>
        {
            var summary = PurchaseOrderRules.Payments(po, po.Payments);
            return new PartnerPayableLineDto
            {
                PurchaseOrderId = po.Id,
                Code = po.Code,
                Status = po.Status,
                AmountDue = summary.AmountDue,
                ReceivedValue = summary.ReceivedValue,
                AmountPaid = summary.AmountPaid,
                PayableBalance = summary.PayableBalance,
                PaymentState = summary.State
            };
        }).ToList();

        return new PartnerPayablesDto
        {
            PartnerId = partner.Id,
            PartnerName = partner.Name,
            Currency = CurrencyPrecision.Normalize(currency.Value.BaseCurrency),
            TotalPayable = rows.Sum(x => x.PayableBalance),
            PurchaseOrders = rows
        };
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public static class PurchaseOrderPaymentMapping
{
    // Gắn phần tiền vào DTO PO (chỉ khi được xem giá — quyết định 4)
    public static PurchaseOrderDto WithPayments(this PurchaseOrderDto dto, PurchaseOrder po, bool includePrices)
    {
        if (!includePrices)
            return dto;

        var summary = PurchaseOrderRules.Payments(po, po.Payments);
        dto.AmountPaid = summary.AmountPaid;
        dto.ReceivedValue = summary.ReceivedValue;
        dto.AmountDue = summary.AmountDue;
        dto.PayableBalance = summary.PayableBalance;
        dto.PaymentState = summary.State;
        dto.Payments = po.Payments.OrderBy(x => x.PaidAt).ThenBy(x => x.Id).Select(x => new PartnerPaymentDto
        {
            PaymentId = x.Id,
            Kind = x.Kind,
            Amount = x.Amount,
            PaidAt = x.PaidAt,
            Method = x.Method,
            Reference = x.Reference,
            Note = x.Note,
            CreatedByUserId = x.CreatedByUserId,
            VoidedAt = x.VoidedAt,
            VoidReason = x.VoidReason
        }).ToList();
        return dto;
    }
}
