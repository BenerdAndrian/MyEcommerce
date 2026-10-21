using Application.Common.Geocoding;
using Infrastructure.Geocoding.Preview;
using es;

// Một nơi kiểm địa chỉ nhập vào + xác nhận tọa độ (s15c). Trước đây cùng một đoạn kiểm được chép 4 lần
// (tạo/sửa địa chỉ khách, tạo/sửa kho) với thông báo và cách kiểm tọa độ lệch nhau.
// - Việt Nam: bắt buộc tỉnh + phường (phường thuộc tỉnh), không dùng StateProvince/City.
// - Quốc tế: bắt buộc StateProvince, City, PostalCode; không dùng tỉnh/phường VN.
// - Tọa độ: preview đáng tin → lấy tọa độ đã geocode (không tin tọa độ client); không đáng tin → client chọn trên
//   bản đồ, kiểm khoảng hợp lệ. Preview chỉ dùng một lần (xóa sau khi lưu).
public sealed record AddressInput(int CountryId, int? ProvinceId, int? WardId, string? StateProvince, string? City, string? PostalCode);

public sealed record ValidatedAddress(Countries Country, Province? Province, Ward? Ward);

public sealed record ConfirmedLocation(double Latitude, double Longitude, GeocodingPreviewData Preview)
{
    public GeocodingSource Source => GeocodingPreviewConfirmation.ResolveSource(Preview, Latitude, Longitude);
}

public interface IAddressInputService
{
    Task<ValidatedAddress> ValidateAsync(AddressInput input, CancellationToken cancellationToken = default);
    Task<ConfirmedLocation> ConfirmLocationAsync(Guid? previewToken, double? latitude, double? longitude, CancellationToken cancellationToken = default);
    Task ConsumePreviewAsync(Guid previewToken, CancellationToken cancellationToken = default);
}

public class AddressInputService(
    IBaseRepository<Countries> countries,
    IProvinceRepository provinces,
    IWardRepository wards,
    IGeocodingPreviewStore previews) : IAddressInputService
{
    public async Task<ValidatedAddress> ValidateAsync(AddressInput input, CancellationToken cancellationToken = default)
    {
        var country = await countries.GetByIdAsync(input.CountryId)
            ?? throw new NotFoundException("Không tìm thấy quốc gia/ vùng lãnh thổ này.");

        if (country.CountryName != "Vietnam")
        {
            if (input.ProvinceId != null || input.WardId != null)
                throw new BadRequestException("Tỉnh/thành và phường/xã chỉ dùng cho địa chỉ Việt Nam.");
            if (string.IsNullOrWhiteSpace(input.StateProvince))
                throw new BadRequestException("Vui lòng nhập bang/tỉnh (StateProvince).");
            if (string.IsNullOrWhiteSpace(input.City))
                throw new BadRequestException("Vui lòng nhập thành phố (City).");
            if (string.IsNullOrWhiteSpace(input.PostalCode))
                throw new BadRequestException("Vui lòng nhập mã bưu chính.");
            return new ValidatedAddress(country, null, null);
        }

        if (!string.IsNullOrWhiteSpace(input.StateProvince) || !string.IsNullOrWhiteSpace(input.City))
            throw new BadRequestException("Địa chỉ Việt Nam dùng tỉnh/thành và phường/xã, không dùng StateProvince/City.");
        if (input.ProvinceId == null)
            throw new BadRequestException("Vui lòng chọn tỉnh/thành.");
        if (input.WardId == null)
            throw new BadRequestException("Vui lòng chọn phường/xã.");

        var province = await provinces.GetByIdAsync(input.ProvinceId.Value)
            ?? throw new BadRequestException("Tỉnh/thành không tồn tại.");
        var ward = await wards.GetByIdAsync(input.WardId.Value)
            ?? throw new BadRequestException("Phường/xã không tồn tại.");
        if (ward.ProvinceId != province.Id)
            throw new BadRequestException("Phường/xã không thuộc tỉnh/thành đã chọn.");

        return new ValidatedAddress(country, province, ward);
    }

    public async Task<ConfirmedLocation> ConfirmLocationAsync(Guid? previewToken, double? latitude, double? longitude, CancellationToken cancellationToken = default)
    {
        if (previewToken is not { } token || token == Guid.Empty)
            throw new BadRequestException("Vui lòng thực hiện geocoding preview trước.");

        var preview = await previews.GetAsync(token, cancellationToken)
            ?? throw new BadRequestException("Geocoding preview không tồn tại hoặc đã hết hạn.");

        if (preview.IsReliable)
        {
            if (preview.Latitude == null || preview.Longitude == null)
                throw new BadRequestException("Geocoding preview không có tọa độ hợp lệ.");
            return new ConfirmedLocation(preview.Latitude.Value, preview.Longitude.Value, preview);
        }

        if (latitude == null || longitude == null)
            throw new BadRequestException("Vui lòng chọn vị trí trên bản đồ.");
        CoordinateValidator.Validate(latitude, longitude);
        return new ConfirmedLocation(latitude.Value, longitude.Value, preview);
    }

    public Task ConsumePreviewAsync(Guid previewToken, CancellationToken cancellationToken = default) =>
        previews.DeleteAsync(previewToken, cancellationToken);
}
