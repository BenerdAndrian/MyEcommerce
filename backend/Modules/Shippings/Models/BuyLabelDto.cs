public class BuyLabelRequest
{
    public int? OrderWarehouseShipmentId { get; set; }

    public string? ExternalOrderId { get; set; }

    // Mã shop/điểm lấy hàng của kho ở provider (null = mặc định của provider)
    public string? ProviderShopId { get; set; }

    // Đủ dữ liệu để provider không tạo shipment lúc báo giá (GHN) tạo đơn: địa chỉ, kiện, hàng.
    // EasyPost bỏ qua (shipment đã có sẵn ở EasyPost).
    public LabelShipmentDetails? Details { get; set; }

    public List<ParcelBuyLabelRequest> Parcels { get; set; } = [];
}

public class ParcelBuyLabelRequest
{
    public int ParcelId { get; set; }

    // EasyPost: id shipment tạo lúc báo giá. Provider không tạo trước (GHN): mã tham chiếu do ta
    // sinh (IShippingProvider.BuildParcelReference), gửi làm client_order_code để chống tạo trùng.
    public string ExternalShipmentId { get; set; } = null!;

    public string ExternalRateId { get; set; } = null!;

    public LabelBuyRequestBody? RequestBody { get; set; }
}

public class LabelBuyRequestBody
{
    public string Carrier { get; set; } = null!;

    public string Service { get; set; } = null!;
}

public class LabelShipmentDetails
{
    public Address FromAddress { get; set; } = null!;
    public Address ToAddress { get; set; } = null!;
    // Tổng tiền thu hộ (COD) các kiện, tiền tệ order; 0 = không thu hộ. Hãng tạo một đơn / kiện đọc LabelParcelDetails.CodAmount
    public decimal CodAmount { get; set; }
    public List<LabelParcelDetails> Parcels { get; set; } = [];
}

public class LabelParcelDetails
{
    public int ParcelId { get; set; }
    // gram / cm (đơn vị nội bộ)
    public decimal Weight { get; set; }
    public decimal Length { get; set; }
    public decimal Width { get; set; }
    public decimal Height { get; set; }
    // Giá trị hàng trong kiện (khai báo bảo hiểm), tiền tệ order
    public decimal DeclaredValue { get; set; }
    // Tiền hãng thu hộ ở kiện này (COD), tiền tệ order; 0 = không thu hộ
    public decimal CodAmount { get; set; }
    public List<LabelItemDetails> Items { get; set; } = [];
}

public class LabelItemDetails
{
    public string Name { get; set; } = null!;
    public string? Code { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}
