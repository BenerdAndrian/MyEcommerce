public class MergeParcelRequest
{
    // Ít nhất 2 parcel cùng shipment, cùng loại (normal/oversized)
    public List<int> ParcelIds { get; set; } = [];
}
