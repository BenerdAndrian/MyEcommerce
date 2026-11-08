using System.Net;
using System.Text.Json.Serialization;

// Kiểu dữ liệu API GHN (envelope, đơn, chi tiết, hủy, in, danh mục địa chỉ) + lỗi xác định từ GHN
// Lỗi xác định từ GHN (validation, không tìm thấy đơn, sai shop...). Message không chứa token/shop.
public class GhnApiException : HttpRequestException
{
    public GhnApiException(string codeMessage, string? message, int statusCode)
        : base($"GHN: {codeMessage}", null, (HttpStatusCode)statusCode)
    {
        CodeMessage = codeMessage;
        ApiMessage = message;
    }

    public string CodeMessage { get; }
    public string? ApiMessage { get; }

    // GHN đối chiếu tên đường với phường/xã (mô hình 2 cấp từ 07/2025): sai → TO_ADDRESS_CONFLICT (staging, s13)
    private static readonly HashSet<string> AddressRejectionCodes = ["TO_ADDRESS_CONFLICT"];

    public bool IsAddressRejected => AddressRejectionCodes.Contains(CodeMessage);

    public bool IsNotFound =>
        CodeMessage == "ORDER_NOT_FOUND" ||
        (ApiMessage?.Contains("không tồn tại", StringComparison.OrdinalIgnoreCase) ?? false);
}

public class GhnEnvelope<T> where T : class
{
    [JsonPropertyName("code")] public int Code { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
    [JsonPropertyName("code_message")] public string? CodeMessage { get; set; }
    [JsonPropertyName("data")] public T? Data { get; set; }
}

public class GhnOrderData
{
    [JsonPropertyName("order_code")] public string? OrderCode { get; set; }
    [JsonPropertyName("total_fee")] public decimal TotalFee { get; set; }
    [JsonPropertyName("expected_delivery_time")] public DateTime? ExpectedDeliveryTime { get; set; }
}

public class GhnOrderDetail
{
    [JsonPropertyName("order_code")] public string? OrderCode { get; set; }
    [JsonPropertyName("client_order_code")] public string? ClientOrderCode { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("shop_id")] public long ShopId { get; set; }
    [JsonPropertyName("updated_date")] public DateTime? UpdatedDate { get; set; }
    // Thu hộ (COD): số tiền, đã thu / đã chuyển về shop + ngày (null hoặc 0001-01-01 = chưa)
    [JsonPropertyName("cod_amount")] public decimal CodAmount { get; set; }
    [JsonPropertyName("is_cod_collected")] public bool IsCodCollected { get; set; }
    [JsonPropertyName("cod_collect_date")] public DateTime? CodCollectDate { get; set; }
    [JsonPropertyName("is_cod_transferred")] public bool IsCodTransferred { get; set; }
    [JsonPropertyName("cod_transfer_date")] public DateTime? CodTransferDate { get; set; }
}

public class GhnCancelResult
{
    [JsonPropertyName("order_code")] public string? OrderCode { get; set; }
    [JsonPropertyName("result")] public bool Result { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
}

public class GhnPrintToken
{
    [JsonPropertyName("token")] public string Token { get; set; } = string.Empty;
}

public class GhnLocation
{
    [JsonPropertyName("_id")] public int Id { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("extension_names")] public List<string>? ExtensionNames { get; set; }
    [JsonPropertyName("status")] public int Status { get; set; }
}

// Danh mục tỉnh (nạp 1 lần) + phường theo tỉnh (nạp khi cần), so khớp theo khóa không phân biệt
// kiểu đặt dấu và hoa/thường. Trả về đúng tên GHN để gửi nguyên văn.
public class GhnLocationCatalog
{
    private readonly List<GhnLocation> _provinces;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, List<GhnLocation>> _wards = new();

    public GhnLocationCatalog(List<GhnLocation> provinces)
    {
        _provinces = provinces;
    }

    internal static string Key(string value) =>
        VietnameseText.ModernToneMarks(value.Trim()).ToLowerInvariant();

    private static bool Matches(GhnLocation location, string key) =>
        Key(location.Name) == key || (location.ExtensionNames?.Any(x => Key(x) == key) ?? false);

    public bool TryResolve(string province, string ward, out string ghnProvince, out string? ghnWard, out int provinceId)
    {
        var key = Key(province);
        var match = _provinces.FirstOrDefault(x => Matches(x, key));

        ghnProvince = match?.Name ?? province;
        provinceId = match?.Id ?? 0;
        ghnWard = null;

        if (match != null && _wards.TryGetValue(match.Id, out var wards))
            ghnWard = wards.FirstOrDefault(x => Matches(x, Key(ward)))?.Name;

        return match != null;
    }

    public async Task<string?> ResolveWardAsync(int provinceId, string ward, Func<int, Task<List<GhnLocation>>> load)
    {
        if (!_wards.TryGetValue(provinceId, out var wards))
        {
            wards = (await load(provinceId)).Where(x => x.Status == 1).ToList();
            _wards[provinceId] = wards;
        }

        var key = Key(ward);
        return wards.FirstOrDefault(x => Matches(x, key))?.Name;
    }
}
