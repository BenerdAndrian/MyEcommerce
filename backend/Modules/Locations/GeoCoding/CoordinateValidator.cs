namespace Application.Common.Geocoding;

public static class CoordinateValidator
{
    public static bool IsValid(
        double latitude,
        double longitude)
    {
        return latitude is >= -90 and <= 90
            && longitude is >= -180 and <= 180;
    }

    public static void Validate(
        double? latitude,
        double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue)
        {
            throw new BadRequestException(
                "Vĩ độ và kinh độ phải gửi cùng nhau.");
        }

        if (!latitude.HasValue)
            return;

        if (latitude.Value < -90 || latitude.Value > 90)
        {
            throw new BadRequestException(
                "Vĩ độ phải trong khoảng -90 đến 90.");
        }

        if (longitude!.Value < -180 || longitude.Value > 180)
        {
            throw new BadRequestException(
                "Kinh độ phải trong khoảng -180 đến 180.");
        }
    }
}
