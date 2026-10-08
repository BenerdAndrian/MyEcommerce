public class InspectionResultDto
{
    public InspectionStatus Status { get; set; }
    public InspectionReason Reason { get; set; }
    public string? Note { get; set; }
    public DateTime? InspectedAt { get; set; }
}