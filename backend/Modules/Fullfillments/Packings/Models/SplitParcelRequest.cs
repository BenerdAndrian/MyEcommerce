// Các sản phẩm (và số lượng) tách khỏi parcel hiện tại sang 1 parcel mới
public class SplitParcelRequest
{
    public List<SplitParcelItemRequest> ParcelItems { get; set; } = [];
}

public class SplitParcelItemRequest
{
    public int ProductVariantId { get; set; }

    public int Quantity { get; set; }
}
