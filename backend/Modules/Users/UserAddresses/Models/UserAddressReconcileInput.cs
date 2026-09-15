public class AddressReconcileInput
{
    public int UserAddressId { get; set; }

    public string Province { get; set; } = null!;
    public string District { get; set; } = null!;
    public string Ward { get; set; } = null!;
    public string AddressLine { get; set; } = null!;

    public string ReceiverName { get; set; } = null!;
    public string Phone { get; set; } = null!;
}