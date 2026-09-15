public class ParcelCache
{

    public decimal ParcelWidth { get; set; }

    public decimal ParcelLength { get; set; }

    public decimal ParcelHeight { get; set; }

    public decimal ParcelWeight { get; set; }
    public List<ParcelItemDto> ParcelItems{set;get;}=null!;
}