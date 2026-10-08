using Domain.Enums;

namespace Infrastructure.Geocoding.Preview;

public static class GeocodingPreviewConfirmation
{
    public static GeocodingSource ResolveSource(
        GeocodingPreviewData preview,
        double latitude,
        double longitude)
    {
        if (preview.Latitude.HasValue &&
            preview.Longitude.HasValue &&
            AreSamePoint(
                preview.Latitude.Value,
                preview.Longitude.Value,
                latitude,
                longitude))
        {
            return GeocodingSource.Provider;
        }

        return GeocodingSource.UserSelected;
    }

    private static bool AreSamePoint(
        double latitude1,
        double longitude1,
        double latitude2,
        double longitude2)
    {
        const double tolerance = 0.000001;

        return Math.Abs(latitude1 - latitude2) <= tolerance
            && Math.Abs(longitude1 - longitude2) <= tolerance;
    }
}
