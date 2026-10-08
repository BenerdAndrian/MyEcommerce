public static class InspectionValidator
{
    public static bool IsValid(
        InspectionStatus status,
        InspectionReason reason)
    {
        return status switch
        {
            InspectionStatus.Pending =>
                reason == InspectionReason.None,

            InspectionStatus.Approved =>
                IsApprovedReason(reason),

            InspectionStatus.Rejected =>
                IsRejectedReason(reason),

            _ => false
        };
    }

    private static bool IsApprovedReason(InspectionReason reason)
    {
        return reason switch
        {
            InspectionReason.ProductConditionAcceptable => true,
            InspectionReason.ProductMatchesReturnReason => true,
            _ => false
        };
    }

    public static bool IsRejectedReason(InspectionReason reason)
    {
        return reason switch
        {
            InspectionReason.CustomerDamage => true,
            InspectionReason.UsedProduct => true,
            InspectionReason.MissingAccessories => true,
            InspectionReason.MissingParts => true,
            InspectionReason.WrongProductReturned => true,
            InspectionReason.ProductNotAsDescribed => true,
            InspectionReason.OutsideReturnPolicy => true,
            InspectionReason.Other => true,
            _ => false
        };
    }
}