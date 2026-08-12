public class UserAddressResponseDto
{
    public int AddressID { get; set; }

    public string AddressDetail { get; set; } = null!;

    public bool IsDefault { get; set; }
}