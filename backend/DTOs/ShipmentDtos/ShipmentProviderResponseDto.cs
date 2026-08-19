public class ShipmentProviderResponseDto
{
    public int ShipmentProviderId{set;get;}
    public string ShipmentProviderCode{set;get;} = null!;
    public string ShipmentProviderName{set;get;} = null!;
    public bool IsActive{set;get;}
}