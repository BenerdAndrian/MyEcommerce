public class PromotionSnapshotDto
{
    public int PromotionId { get; set; }

    public string PromotionName { get; set; } = null!;

    public object? Target { get; set; }

    public object? Rule { get; set; }

    public object? Reward { get; set; }
}