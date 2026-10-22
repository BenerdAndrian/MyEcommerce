// Luật thuần cho số đã quét (kiện có thể bị sửa / tách / gộp sau khi quét)
public static class PackingScanRules
{
    public static int Effective(ParcelItem item) => Math.Clamp(item.ScannedQuantity, 0, Math.Max(item.Quantity, 0));

    public static bool IsComplete(Parcel parcel) =>
        parcel.ParcelItems.Any(x => x.Quantity > 0) &&
        parcel.ParcelItems.Where(x => x.Quantity > 0).All(x => Effective(x) == x.Quantity);
}

public class ScanParcelItemRequest
{
    [System.ComponentModel.DataAnnotations.StringLength(100)]
    public string? Code { get; set; }

    public int Quantity { get; set; } = 1;
}
