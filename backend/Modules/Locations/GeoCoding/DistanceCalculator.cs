
//thuật toán Haversine tính khoảng cách đường chim bay theo tọa độ [lat,long]
   public static class GeoDistanceCalculator
{
    private const double EarthRadiusKm = 6371.0;

    // Thuật toán Haversine tính khoảng cách đường chim bay
    // theo tọa độ [latitude, longitude]
    public static double? HaversineDistanceKm(
        double? latitude1,
        double? longitude1,
        double? latitude2,
        double? longitude2)
    {
        if (latitude1 == null ||
            longitude1 == null ||
            latitude2 == null ||
            longitude2 == null)
        {
            return null;
        }

        var lat1 = DegreesToRadians(latitude1.Value);
        var lat2 = DegreesToRadians(latitude2.Value);

        var deltaLat =
            DegreesToRadians(latitude2.Value - latitude1.Value);

        var deltaLon =
            DegreesToRadians(longitude2.Value - longitude1.Value);

        var a =
            Math.Sin(deltaLat / 2) *
            Math.Sin(deltaLat / 2)
            +
            Math.Cos(lat1) *
            Math.Cos(lat2) *
            Math.Sin(deltaLon / 2) *
            Math.Sin(deltaLon / 2);

        var c =
            2 * Math.Atan2(
                Math.Sqrt(a),
                Math.Sqrt(1 - a));

        return EarthRadiusKm * c;
    }

    private static double DegreesToRadians(double degrees)
    {
      
        return degrees * Math.PI / 180.0;
    }
}
    
