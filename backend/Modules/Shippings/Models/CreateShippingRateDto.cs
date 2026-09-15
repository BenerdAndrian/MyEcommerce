public class CreateShippingRateDto
{
    public Address ToAddress{set;get;} = null!;
    public Address FromAddress{set;get;} = null!;
    public List<ParcelSpecDto> ParcelSpec{set;get;} =null!;
}