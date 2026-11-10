using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// s15k (design/reason-catalog.md phần A): lý do có hành vi nghiệp vụ nằm trong enum (hủy đơn, trả, đổi, kiểm hàng) —
// không cho sửa tự do vì đổi chúng là đổi luật. Đây là MỘT chỗ gắn nhãn tiếng Việt cho các enum đó để frontend
// không phải hardcode số. Thêm giá trị enum mới thì thêm nhãn ở đây (test kiểm mọi giá trị đều có nhãn).
public sealed record ReasonOptionDto(int Code, string Name, string Label, bool RequiresNote, string? Outcome);

public static class ReasonCatalog
{
    public static readonly string[] Kinds = ["cancel-request", "return", "exchange", "inspection"];

    public static List<ReasonOptionDto>? Options(string kind) => kind.ToLowerInvariant() switch
    {
        "cancel-request" => Enum.GetValues<CancellationReasons>()
            .Select(x => Option(x, CancelLabel(x), requiresNote: x == CancellationReasons.Other)).ToList(),
        "return" => Enum.GetValues<ReturnReason>().Select(x => Option(x, ReturnLabel(x))).ToList(),
        "exchange" => Enum.GetValues<ExchangeReason>().Select(x => Option(x, ExchangeLabel(x))).ToList(),
        // Kết quả kiểm hàng: nhóm chấp nhận / từ chối lấy từ InspectionValidator (luật duy nhất)
        "inspection" => Enum.GetValues<InspectionReason>()
            .Where(x => x != InspectionReason.None)
            .Select(x => Option(x, InspectionLabel(x),
                requiresNote: x == InspectionReason.Other,
                outcome: InspectionValidator.IsValid(InspectionStatus.Approved, x) ? "accept" : "reject"))
            .ToList(),
        _ => null
    };

    private static ReasonOptionDto Option<T>(T value, string label, bool requiresNote = false, string? outcome = null) where T : struct, Enum =>
        new(Convert.ToInt32(value), value.ToString(), label, requiresNote, outcome);

    public static string CancelLabel(CancellationReasons reason) => reason switch
    {
        CancellationReasons.OrderedByMistake => "Đặt nhầm sản phẩm / số lượng",
        CancellationReasons.ChangeProduct => "Muốn đổi sang sản phẩm khác",
        CancellationReasons.ChangeAddress => "Muốn đổi địa chỉ nhận hàng",
        CancellationReasons.BetterPriceFound => "Tìm được giá tốt hơn",
        CancellationReasons.NoLongerNeeded => "Không còn nhu cầu",
        CancellationReasons.DeliveryTooSlow => "Thời gian giao hàng quá lâu",
        CancellationReasons.PaymentIssue => "Gặp vấn đề khi thanh toán",
        CancellationReasons.Other => "Lý do khác",
        _ => reason.ToString()
    };

    public static string ReturnLabel(ReturnReason reason) => reason switch
    {
        ReturnReason.SpoiledProduct => "Sản phẩm bị hư hỏng / lỗi",
        ReturnReason.ProductMisMatch => "Giao sai sản phẩm",
        ReturnReason.ChangeOfMind => "Đổi ý (sản phẩm còn nguyên vẹn, khách chịu phí gửi trả)",
        ReturnReason.NotAsPictured => "Không giống hình ảnh / mô tả (khách chịu phí gửi trả)",
        _ => reason.ToString()
    };

    public static string ExchangeLabel(ExchangeReason reason) => reason switch
    {
        ExchangeReason.MindChange => "Đổi ý (sản phẩm còn nguyên vẹn)",
        ExchangeReason.SpoiledProduct => "Sản phẩm bị hư hỏng / lỗi",
        ExchangeReason.ProductMismatch => "Giao sai sản phẩm",
        _ => reason.ToString()
    };

    public static string InspectionLabel(InspectionReason reason) => reason switch
    {
        InspectionReason.ProductConditionAcceptable => "Tình trạng sản phẩm đạt yêu cầu",
        InspectionReason.ProductMatchesReturnReason => "Đúng như lý do khách nêu",
        InspectionReason.CustomerDamage => "Hư hỏng do khách hàng",
        InspectionReason.UsedProduct => "Sản phẩm đã qua sử dụng",
        InspectionReason.MissingAccessories => "Thiếu phụ kiện",
        InspectionReason.MissingParts => "Thiếu linh kiện / bộ phận",
        InspectionReason.WrongProductReturned => "Gửi trả sai sản phẩm",
        InspectionReason.ProductNotAsDescribed => "Không đúng như mô tả của khách",
        InspectionReason.OutsideReturnPolicy => "Ngoài chính sách đổi / trả",
        InspectionReason.Other => "Lý do khác",
        _ => reason.ToString()
    };
}

// GET api/reason-options/{kind}: kind = cancel-request | return | exchange | inspection
[ApiController]
[Authorize]
[Route("api/reason-options")]
public class ReasonOptionsController : ControllerBase
{
    [HttpGet("{kind}")]
    [ProducesResponseType<List<ReasonOptionDto>>(StatusCodes.Status200OK)]
    public IActionResult Get(string kind) =>
        ReasonCatalog.Options(kind) is { } options
            ? Ok(options)
            : throw new NotFoundException($"Không có danh sách lý do \"{kind}\". Có: {string.Join(", ", ReasonCatalog.Kinds)}.");
}
