using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Add-on khi đổi / trả (user duyệt 2026-10-23, business rule 37):
// - Không tự hoàn phí add-on theo hàng trả. Admin quyết định từng add-on sau khi hàng trả đạt kiểm định (vật tư chưa dùng
//   và thu hồi được, hàng lỗi / giao sai…), có lý do (mẫu hoặc tự nhập).
// - Add-on Admin đánh dấu KHÔNG hoàn (khắc tên đã làm…) chỉ hoàn được khi lỗi do shop: trả hàng (lý do luôn là lỗi / giao sai)
//   hoặc đổi hàng vì lỗi / giao sai — không hoàn khi đổi vì đổi ý.
// - Đổi sang món mới: add-on cũ KHÔNG tự chuyển; khách chọn add-on mới cho món thay thế (AfterSaleExchangeAddOn), tính vào
//   chênh lệch giá; vật tư giữ tồn ở kho gửi hàng đổi, quy cách đóng gói theo add-on.

// Bản chụp add-on khách chọn cho món thay thế (cùng trường với OrderItemAddOn)
public class AfterSaleExchangeAddOn
{
    public int Id { get; set; }
    public int ExchangeItemId { get; set; }
    public int AddOnId { get; set; }
    public int? ChoiceId { get; set; }
    public string Name { get; set; } = null!;
    public string? ChoiceLabel { get; set; }
    public string? Text { get; set; }
    public decimal UnitPrice { get; set; }
    public int ChargeQuantity { get; set; }
    public decimal Amount { get; set; }
    public bool IsRefundable { get; set; }
    public bool IsPersonalised { get; set; }
    public AddOnPackagingEffect PackagingEffect { get; set; }
    public int? MaterialVariantId { get; set; }
    public int MaterialQuantity { get; set; }

    public static AfterSaleExchangeAddOn From(CheckoutItemAddOn x) => new()
    {
        AddOnId = x.AddOnId,
        ChoiceId = x.ChoiceId,
        Name = x.Name,
        ChoiceLabel = x.ChoiceLabel,
        Text = x.Text,
        UnitPrice = x.UnitPrice,
        ChargeQuantity = x.ChargeQuantity,
        Amount = x.Amount,
        IsRefundable = x.IsRefundable,
        IsPersonalised = x.IsPersonalised,
        PackagingEffect = x.PackagingEffect,
        MaterialVariantId = x.MaterialVariantId,
        MaterialQuantity = x.MaterialQuantity
    };
}

public class AfterSaleExchangeAddOnConfiguration : IEntityTypeConfiguration<AfterSaleExchangeAddOn>
{
    public void Configure(EntityTypeBuilder<AfterSaleExchangeAddOn> builder)
    {
        builder.ToTable("AfterSaleExchangeAddOns");
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ChoiceLabel).HasMaxLength(100);
        builder.Property(x => x.Text).HasMaxLength(ProductAddOnRules.MaxText);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.HasIndex(x => x.AddOnId);
        builder.HasOne<AfterSalesExchangeItem>().WithMany(x => x.AddOns).HasForeignKey(x => x.ExchangeItemId).OnDelete(DeleteBehavior.Cascade);
    }
}

// Luật thuần hoàn phí add-on (một chỗ)
public static class AddOnRefundRules
{
    public const string NotApprovedMessage = "Chỉ hoàn phí add-on sau khi hàng trả đạt kiểm định.";
    public const string AlreadyRecordedMessage = "Add-on này đã được ghi hoàn cho yêu cầu này.";
    public const string NonRefundableMessage =
        "Add-on này không hoàn khi đổi vì đổi ý (đã thực hiện đúng yêu cầu); chỉ hoàn khi hàng lỗi hoặc shop giao sai.";

    // Lỗi do shop: trả hàng (lý do luôn là lỗi / giao sai) hoặc đổi vì lỗi / giao sai
    public static bool IsShopFault(AfterSaleType type, ExchangeReason? exchangeReason) =>
        type == AfterSaleType.Return || exchangeReason is ExchangeReason.SpoiledProduct or ExchangeReason.ProductMismatch;

    public static string? NotAllowedReason(bool isRefundable, AfterSaleType type, ExchangeReason? exchangeReason) =>
        !isRefundable && !IsShopFault(type, exchangeReason) ? NonRefundableMessage : null;

    // Tối đa hoàn cho yêu cầu này: phần của số đơn vị đổi / trả (làm tròn tiền tệ), không vượt phần còn chưa hoàn của add-on
    public static decimal Cap(decimal paidAddOn, int lineQuantity, int units, decimal alreadyRefunded, string currency)
    {
        if (lineQuantity <= 0 || units <= 0)
            return 0m;
        var share = units >= lineQuantity ? paidAddOn : CurrencyPrecision.Round(paidAddOn * units / lineQuantity, currency);
        return Math.Max(0m, Math.Min(share, paidAddOn - alreadyRefunded));
    }
}

// ---------- DTO ----------
public class AddOnRefundRequest
{
    public List<AddOnRefundItem> Items { get; set; } = [];
    public int? ReasonTemplateId { get; set; }
    public string? Reason { get; set; }
}

public class AddOnRefundItem
{
    public int OrderItemAddOnId { get; set; }
    // null = hoàn tối đa cho yêu cầu này
    public decimal? Amount { get; set; }
}

// Admin xem trước: add-on của dòng đổi / trả, đã trả bao nhiêu, đã hoàn bao nhiêu, tối đa hoàn được cho yêu cầu này
public class AddOnRefundOptionDto
{
    public int OrderItemAddOnId { get; set; }
    public string Name { get; set; } = "";
    public string? ChoiceLabel { get; set; }
    public string? Text { get; set; }
    public bool IsRefundable { get; set; }
    public bool IsPersonalised { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RefundedAmount { get; set; }
    public decimal MaxRefundable { get; set; }
    // Lý do không hoàn được (null = được)
    public string? NotAllowedReason { get; set; }
}

// ---------- Service ----------
public interface IAfterSaleAddOnService
{
    Task<List<AddOnRefundOptionDto>> GetRefundOptionsAsync(int afterSaleId, CancellationToken ct = default);
    Task<List<PaymentRefundDto>> RefundAsync(int afterSaleId, AddOnRefundRequest request, CancellationToken ct = default);
}

public class AfterSaleAddOnService(
    StoreDbContext db,
    IPaymentRefundService refunds,
    IReasonTemplateService reasons,
    IUnitOfWork unitOfWork) : IAfterSaleAddOnService
{
    public async Task<List<AddOnRefundOptionDto>> GetRefundOptionsAsync(int afterSaleId, CancellationToken ct = default)
    {
        var (afterSale, line, currency) = await LoadAsync(afterSaleId, ct);
        var refunded = await refunds.GetAddOnRefundedAsync(line.Id);
        var recordedHere = await refunds.GetAddOnIdsRecordedForAfterSaleAsync(afterSaleId);
        var approved = afterSale.InspectionStatus == InspectionStatus.Approved;

        return line.AddOns.OrderBy(x => x.Id).Select(x =>
        {
            var paid = OrderItemPricing.PaidAddOnAmount(x);
            var done = refunded.GetValueOrDefault(x.Id);
            var notAllowed = !approved
                ? AddOnRefundRules.NotApprovedMessage
                : recordedHere.Contains(x.Id)
                    ? AddOnRefundRules.AlreadyRecordedMessage
                    : AddOnRefundRules.NotAllowedReason(x.IsRefundable, afterSale.AfterSaleType, afterSale.ExchangeReason);
            return new AddOnRefundOptionDto
            {
                OrderItemAddOnId = x.Id,
                Name = x.Name,
                ChoiceLabel = x.ChoiceLabel,
                Text = x.Text,
                IsRefundable = x.IsRefundable,
                IsPersonalised = x.IsPersonalised,
                PaidAmount = paid,
                RefundedAmount = done,
                MaxRefundable = notAllowed == null
                    ? AddOnRefundRules.Cap(paid, line.Quantity, afterSale.Item.ReturnQuantity, done, currency)
                    : 0m,
                NotAllowedReason = notAllowed
            };
        }).ToList();
    }

    public async Task<List<PaymentRefundDto>> RefundAsync(int afterSaleId, AddOnRefundRequest request, CancellationToken ct = default)
    {
        if (request.Items is not { Count: > 0 })
            throw new BadRequestException("Chọn ít nhất một add-on để hoàn.");
        if (request.Items.GroupBy(x => x.OrderItemAddOnId).Any(g => g.Count() > 1))
            throw new BadRequestException("Mỗi add-on chỉ được gửi một lần.");

        var reason = (await reasons.ResolveAsync(ReasonPurpose.AddOnRefund, new ReasonInput(request.ReasonTemplateId, request.Reason)))!;
        var options = (await GetRefundOptionsAsync(afterSaleId, ct)).ToDictionary(x => x.OrderItemAddOnId);
        var (afterSale, line, _) = await LoadAsync(afterSaleId, ct);

        var created = new List<PaymentRefund>();
        await unitOfWork.BeginTransactionAsync();
        try
        {
            foreach (var item in request.Items)
            {
                if (!options.TryGetValue(item.OrderItemAddOnId, out var option))
                    throw new BadRequestException($"Add-on {item.OrderItemAddOnId} không thuộc dòng hàng của yêu cầu này.");
                if (option.NotAllowedReason == AddOnRefundRules.AlreadyRecordedMessage)
                    throw new ConflictException($"{option.Name}: {option.NotAllowedReason}");
                if (option.NotAllowedReason != null)
                    throw new BadRequestException($"{option.Name}: {option.NotAllowedReason}");

                var amount = item.Amount ?? option.MaxRefundable;
                if (amount <= 0m || amount > option.MaxRefundable)
                    throw new BadRequestException($"{option.Name}: số tiền hoàn phải lớn hơn 0 và tối đa {option.MaxRefundable}.");

                var addOn = line.AddOns.Single(x => x.Id == item.OrderItemAddOnId);
                if (await refunds.AddAfterSaleAddOnAsync(afterSale.Id, line, addOn, amount, reason) is { } refund)
                    created.Add(refund);
            }

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync();
            throw;
        }

        var ids = created.Select(x => x.Id).ToHashSet();
        // Lọc theo after-sale (trước: 200 khoản đầu của cả hệ thống, sắp cũ trước → shop nhiều khoản hoàn thì trả về rỗng)
        return (await refunds.GetAsync(null, 200, afterSaleId: afterSale.Id)).Where(x => ids.Contains(x.Id)).ToList();
    }

    private async Task<(AfterSales AfterSale, OrderItem Line, string Currency)> LoadAsync(int afterSaleId, CancellationToken ct)
    {
        var afterSale = await db.Set<AfterSales>().AsNoTracking().Include(x => x.Item)
            .FirstOrDefaultAsync(x => x.Id == afterSaleId, ct)
            ?? throw new NotFoundException("Không tìm thấy yêu cầu đổi / trả.");
        var line = await db.Set<OrderItem>().Include(x => x.AddOns)
            .FirstOrDefaultAsync(x => x.Id == afterSale.Item.OrderItemId, ct)
            ?? throw new NotFoundException("Không tìm thấy dòng hàng của yêu cầu.");
        var currency = await db.Set<Order>().Where(x => x.Id == afterSale.OrderId).Select(x => x.Currency).FirstAsync(ct);
        return (afterSale, line, currency);
    }
}

// ---------- API ----------
[ApiController]
[Authorize(Roles = "Admin")]
public class AfterSaleAddOnController(IAfterSaleAddOnService addOns) : ControllerBase
{
    [HttpGet("api/after-sales/{afterSaleId:int}/addon-refunds")]
    [ProducesResponseType<List<AddOnRefundOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(int afterSaleId, CancellationToken ct) => Ok(await addOns.GetRefundOptionsAsync(afterSaleId, ct));

    // Body: { items: [{ orderItemAddOnId, amount? }], reasonTemplateId?, reason? } → nghĩa vụ hoàn (duyệt / hoàn ở api/admin/payment-refunds)
    [HttpPost("api/after-sales/{afterSaleId:int}/addon-refunds")]
    [ProducesResponseType<List<PaymentRefundDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Refund(int afterSaleId, AddOnRefundRequest request, CancellationToken ct) =>
        Ok(await addOns.RefundAsync(afterSaleId, request, ct));
}
