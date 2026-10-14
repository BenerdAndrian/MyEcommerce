public class CreateShippingRateDto
{
    public Address ToAddress{set;get;} = null!;
    public Address FromAddress{set;get;} = null!;
    public List<ParcelSpecDto> ParcelSpec{set;get;} =null!;
    // Mã shop/điểm lấy hàng của kho ở provider (WarehouseShippingProvider.ExternalShopId); null = mặc định của provider
    public string? ProviderShopId{set;get;}
    // Giá trị hàng (tiền tệ order) để provider tính bảo hiểm nếu có; null = không khai báo
    public decimal? DeclaredValue{set;get;}
}
