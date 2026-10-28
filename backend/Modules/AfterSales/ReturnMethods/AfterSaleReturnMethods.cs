// R3 (s15v, design/pos.md §13): cách khách đưa hàng đổi / trả về shop. Điểm mở rộng: mỗi cách một IAfterSaleReturnMethod
// (lõi: Carrier; module cửa hàng: InStore). Thêm cách mới = thêm một class, không if/else trong service after-sales.
public enum ReturnMethod
{
    // Vận đơn trả hàng (khách → kho) qua hãng vận chuyển
    Carrier = 0,
    // Khách mang tới cửa hàng; nhân viên nhận + kiểm tại quầy
    InStore = 1
}

public interface IAfterSaleReturnMethod
{
    ReturnMethod Method { get; }
    // Có tạo vận đơn trả hàng không (InStore: không)
    bool UsesCarrierShipment { get; }
    // Kiểm điểm nhận lúc tạo yêu cầu (vd. cửa hàng còn hoạt động); lỗi → BadRequest / NotFound
    Task ValidateDropOffAsync(int? dropOffId, CancellationToken ct = default);
}

public sealed class CarrierReturnMethod : IAfterSaleReturnMethod
{
    public ReturnMethod Method => ReturnMethod.Carrier;
    public bool UsesCarrierShipment => true;

    public Task ValidateDropOffAsync(int? dropOffId, CancellationToken ct = default) =>
        dropOffId == null ? Task.CompletedTask : throw new BadRequestException("Gửi qua hãng vận chuyển không chọn cửa hàng.");
}

// Một chỗ chọn cách gửi trả theo giá trị đã lưu / khách chọn
public interface IAfterSaleReturnMethods
{
    IAfterSaleReturnMethod Get(ReturnMethod method);
}

public sealed class AfterSaleReturnMethods(IEnumerable<IAfterSaleReturnMethod> methods) : IAfterSaleReturnMethods
{
    // Fail closed: cách chưa đăng ký (vd. gói không có module cửa hàng) → 400
    public IAfterSaleReturnMethod Get(ReturnMethod method) =>
        methods.FirstOrDefault(x => x.Method == method)
        ?? throw new BadRequestException("Cách gửi trả hàng này chưa được hỗ trợ.");
}
