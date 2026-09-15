namespace Application.Common.Geocoding;

public static class CoordinateValidator
{
    public static void Validate(
        double? latitude,
        double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue)
        {
            throw new ArgumentException(
                "Latitude and Longitude must be provided together.");
        }

        if (!latitude.HasValue)
            return;

        if (latitude.Value < -90 || latitude.Value > 90)
        {
            throw new ArgumentException(
                "Latitude must be between -90 and 90.");
        }

        if (longitude!.Value < -180 || longitude.Value > 180)
        {
            throw new ArgumentException(
                "Longitude must be between -180 and 180.");
        }
    }
}
