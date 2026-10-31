// R3 (s15v, design/pos.md §13): cách khách đưa hàng đổi / trả về shop. Điểm mở rộng: mỗi cách một IAfterSaleReturnMethod
// (lõi: Carrier; module cửa hàng: InStore). Thêm cách mới = thêm một class, không if/else trong service after-sales.
public enum ReturnMethod
{
    // Vận đơn trả hàng (khách → kho) qua hãng vận chuyển
    Carrier = 0,
    // Khách mang tới cửa hàng; nhân viên nhận + kiểm tại quầy
    InStore = 1,
    // 2026-11-01 (CM7): khách tự gửi bằng hãng bất kỳ tới kho, tự trả cước, khai mã vận đơn; shop không mua nhãn
    SelfShip = 2
}

public interface IAfterSaleReturnMethod
{
    ReturnMethod Method { get; }
    // Có tạo vận đơn trả hàng không (InStore: không)
    bool UsesCarrierShipment { get; }
    // Kiểm điểm nhận lúc tạo yêu cầu (vd. cửa hàng còn hoạt động); lỗi → BadRequest / NotFound
    Task ValidateDropOffAsync(int? dropOffId, CancellationToken ct = default);
    // Nơi khách bàn giao hàng (snapshot): null = địa chỉ lấy hàng khách chọn (vận đơn)
    Task<AfterSaleAddressSnapshot?> HandOverAddressAsync(int? dropOffId, CancellationToken ct = default);
}

public sealed class CarrierReturnMethod : IAfterSaleReturnMethod
{
    public ReturnMethod Method => ReturnMethod.Carrier;
    public bool UsesCarrierShipment => true;

    public Task ValidateDropOffAsync(int? dropOffId, CancellationToken ct = default) =>
        dropOffId == null ? Task.CompletedTask : throw new BadRequestException("Gửi qua hãng vận chuyển không chọn cửa hàng.");

    public Task<AfterSaleAddressSnapshot?> HandOverAddressAsync(int? dropOffId, CancellationToken ct = default) =>
        Task.FromResult<AfterSaleAddressSnapshot?>(null);
}

// Khách tự gửi: không chọn cửa hàng, không có vận đơn của shop; địa chỉ khách nhập là nơi gửi đi (snapshot pickup).
// Kho nhận = kho đã giao món hàng, gán lúc duyệt (AfterSaleService) để khách biết gửi về đâu.
public sealed class SelfShipReturnMethod : IAfterSaleReturnMethod
{
    public ReturnMethod Method => ReturnMethod.SelfShip;
    public bool UsesCarrierShipment => false;

    public Task ValidateDropOffAsync(int? dropOffId, CancellationToken ct = default) =>
        dropOffId == null ? Task.CompletedTask : throw new BadRequestException("Tự gửi hàng không chọn cửa hàng.");

    public Task<AfterSaleAddressSnapshot?> HandOverAddressAsync(int? dropOffId, CancellationToken ct = default) =>
        Task.FromResult<AfterSaleAddressSnapshot?>(null);
}

// Snapshot "nơi bàn giao" là một kho / điểm nhận (cửa hàng): một chỗ cho trả tại quầy (R1) và đơn online mang tới cửa hàng (R3)
public static class AfterSaleAddressSnapshots
{
    public static AfterSaleAddressSnapshot FromWarehouse(Warehouse warehouse, string receiverName, string? phone) => new()
    {
        LogisticAddressType = LogisticAddressType.Pickup,
        ReceiverName = receiverName,
        PhoneNumber = phone ?? warehouse.ContactPhone ?? "",
        CountryName = warehouse.Country.CountryName,
        StateProvince = warehouse.StateProvince,
        City = warehouse.City,
        PostalCode = warehouse.PostalCode,
        ProvinceName = warehouse.Province?.FullName ?? warehouse.StateProvince ?? "",
        WardName = warehouse.Ward?.FullName ?? warehouse.City ?? "",
        AddressDetail = warehouse.AddressDetail,
        Latitude = warehouse.Latitude,
        Longitude = warehouse.Longitude
    };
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

// R3b: hàng đổi đi bằng cách nào sau khi hàng trả đạt kiểm định (luật thuần, một chỗ cho kho + quầy + khách)
public static class AfterSaleReplacementRules
{
    public static void EnsureCanShip(AfterSales afterSale)
    {
        if (afterSale.ReplacementPickupStoreId != null)
            throw new ConflictException("Khách đã hẹn nhận hàng đổi tại cửa hàng: không gửi hàng đổi.");
        if (afterSale.ReturnMethod == ReturnMethod.InStore && afterSale.AfterSaleDeliveryAddressSnapshot == null)
            throw new BadRequestException("Khách chưa cung cấp địa chỉ nhận hàng đổi.");
    }

    // Còn đổi cách nhận hàng đổi được không (chưa giao / chưa tạo vận đơn hàng đổi)
    public static void EnsureReplacementOpen(AfterSales afterSale, bool replacementShipped)
    {
        if (afterSale.AfterSaleType != AfterSaleType.Exchange || afterSale.ExchangeItem == null)
            throw new BadRequestException("Chỉ yêu cầu đổi hàng mới có hàng thay thế.");
        if (afterSale.CompletedAt != null || afterSale.AfterSaleRequestStatus is not (AfterSaleRequestStatus.Approved or AfterSaleRequestStatus.Pending))
            throw new ConflictException("Yêu cầu đổi hàng đã kết thúc.");
        if (replacementShipped)
            throw new ConflictException("Hàng đổi đã được tạo vận đơn: không đổi cách nhận được nữa.");
    }
}
