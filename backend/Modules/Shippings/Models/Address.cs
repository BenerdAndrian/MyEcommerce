public class Address
{
    public string Street{set;get;}=null!;
    // Cấp 1 (tỉnh/thành theo mô hình 2 cấp sau 01/07/2025, hoặc state) và cấp 2 (phường/xã, hoặc city)
    public string FirstUnitLocation{set;get;}=null!;
    public string SecondUnitLocation{set;get;}=null!;
    public string? Zip{set;get;}
    public string Country{set;get;} =null!;
    // Liên hệ (carrier nội địa như GHN bắt buộc tên/số điện thoại người nhận ngay cả khi báo giá)
    public string? ContactName{set;get;}
    public string? ContactPhone{set;get;}
    // Tọa độ (WGS84): hãng giao nội thành (Lalamove) bắt buộc; hãng khác bỏ qua. null = chưa có
    public double? Latitude{set;get;}
    public double? Longitude{set;get;}
}
