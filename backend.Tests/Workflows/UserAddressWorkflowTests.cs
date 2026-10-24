using Application.Addresses.DTOs;
using Application.Common.Geocoding;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Địa chỉ khách + kho (s15): lỗi dữ liệu nhập (thiếu/sai tỉnh, phường không thuộc tỉnh, thiếu preview, tọa độ ngoài
// khoảng) trước đây ném DataAnnotations.ValidationException / ArgumentException → middleware trả 500. Nay 400.
// Kèm luồng tạo / mặc định / xóa / sửa của chủ địa chỉ và chặn người khác.
public class UserAddressWorkflowTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;
    private const int AdminId = 1;

    private sealed record Locations(int CountryId, int ProvinceId, int WardId, int OtherProvinceWardId);

    private static async Task<Locations> SeedLocationsAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        var vietnam = await db.Set<es.Countries>().SingleAsync(x => x.CountryName == "Vietnam");
        var hcm = new es.Province { CountryId = vietnam.Id, FullName = "Thành phố Hồ Chí Minh" };
        var hn = new es.Province { CountryId = vietnam.Id, FullName = "Thành phố Hà Nội" };
        var benThanh = new es.Ward { Province = hcm, FullName = "Phường Bến Thành" };
        var cuaNam = new es.Ward { Province = hn, FullName = "Phường Cửa Nam" };
        db.AddRange(hcm, hn, benThanh, cuaNam);
        await db.SaveChangesAsync();
        return new Locations(vietnam.Id, hcm.Id, benThanh.Id, cuaNam.Id);
    }

    private static Task<Guid> PreviewAsync(AppHarness app, bool reliable = true) =>
        app.RunAsync(sp => sp.GetRequiredService<IGeocodingPreviewStore>().CreateAsync(
            new GeoLocation { Latitude = 10.772, Longitude = 106.698, IsReliable = reliable },
            TimeSpan.FromMinutes(10)));

    private static CreateUserAddressDto Dto(Locations l, Guid? token, bool isDefault = false) => new()
    {
        ReceiverName = "Khách test",
        ReceiverPhone = "0901234567",
        CountryId = l.CountryId,
        ProvinceId = l.ProvinceId,
        WardId = l.WardId,
        AddressDetail = "12 Lê Lợi",
        IsDefault = isDefault,
        PreviewToken = token
    };

    private static IUserAddressService Addresses(IServiceProvider sp) => sp.GetRequiredService<IUserAddressService>();

    [Fact]
    public async Task Invalid_vietnam_address_input_is_a_400_with_a_vietnamese_message()
    {
        await using var app = new AppHarness();
        var l = await SeedLocationsAsync(app);
        app.ActAs(CustomerId, "Customer");

        async Task Refused(Action<CreateUserAddressDto> change, string message, bool reliable = true)
        {
            var dto = Dto(l, await PreviewAsync(app, reliable));
            change(dto);
            var error = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Addresses(sp).CreateAsync(dto)));
            Assert.Equal(message, error.Message);
        }

        await Refused(d => d.WardId = l.OtherProvinceWardId, "Phường/xã không thuộc tỉnh/thành đã chọn.");
        await Refused(d => d.ProvinceId = null, "Vui lòng chọn tỉnh/thành.");
        await Refused(d => d.WardId = 999_999, "Phường/xã không tồn tại.");
        await Refused(d => d.ProvinceId = 999_999, "Tỉnh/thành không tồn tại.");
        await Refused(d => d.City = "HCM", "Địa chỉ Việt Nam dùng tỉnh/thành và phường/xã, không dùng StateProvince/City.");
        await Refused(d => d.PreviewToken = null, "Vui lòng thực hiện geocoding preview trước.");
        await Refused(d => d.PreviewToken = Guid.NewGuid(), "Geocoding preview không tồn tại hoặc đã hết hạn.");
        // Preview không chắc chắn: khách phải chọn trên bản đồ; tọa độ ngoài khoảng → 400 (trước: ArgumentException → 500)
        await Refused(_ => { }, "Vui lòng chọn vị trí trên bản đồ.", reliable: false);
        await Refused(d => (d.Latitude, d.Longitude) = (95, 106), "Vĩ độ phải trong khoảng -90 đến 90.", reliable: false);

        await using var db = app.CreateDbContext();
        Assert.False(await db.Set<UserAddress>().AnyAsync(x => x.AddressDetail == "12 Lê Lợi"));
    }

    [Fact]
    public async Task Owner_creates_switches_default_and_deletes_while_others_are_refused()
    {
        await using var app = new AppHarness();
        var l = await SeedLocationsAsync(app);
        app.ActAs(CustomerId, "Customer");

        var token = await PreviewAsync(app);
        var first = await app.RunAsync(sp => Addresses(sp).CreateAsync(Dto(l, token, isDefault: true)));
        // s15t: địa chỉ lưu + trả id tỉnh / phường (form sửa chọn sẵn, không tra theo tên)
        Assert.Equal((l.CountryId, l.ProvinceId, l.WardId), (first.CountryId, first.ProvinceId, first.WardId));
        await using (var db = app.CreateDbContext())
        {
            var saved = await db.Set<UserAddress>().AsNoTracking().SingleAsync(x => x.Id == first.AddressID);
            Assert.Equal((l.ProvinceId, l.WardId), (saved.ProvinceId, saved.WardId));
        }
        // s15t: danh sách của khách có tên quốc gia (trước thiếu Include → rỗng) + id
        string countryName;
        await using (var db = app.CreateDbContext())
            countryName = (await db.Set<es.Countries>().AsNoTracking().SingleAsync(x => x.Id == l.CountryId)).CountryName;
        var listed = Assert.Single(await app.RunAsync(sp => Addresses(sp).GetMyAddresses()), x => x.AddressID == first.AddressID);
        Assert.Equal((countryName, l.ProvinceId, l.WardId), (listed.CountryName, listed.ProvinceId, listed.WardId));
        // Preview chỉ dùng 1 lần
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Addresses(sp).CreateAsync(Dto(l, token))));
        var second = await app.RunAsync(async sp => await Addresses(sp).CreateAsync(Dto(l, await PreviewAsync(app), isDefault: true)));

        int firstId, secondId;
        await using (var db = app.CreateDbContext())
        {
            var mine = await db.Set<UserAddress>().AsNoTracking().Where(x => x.UserId == CustomerId && x.AddressDetail == "12 Lê Lợi").OrderBy(x => x.Id).ToListAsync();
            Assert.Equal(2, mine.Count);
            (firstId, secondId) = (mine[0].Id, mine[1].Id);
            Assert.Equal(("Thành phố Hồ Chí Minh", "Phường Bến Thành"), (mine[0].ProvinceName, mine[0].WardName));
            // Một mặc định duy nhất trong mọi địa chỉ của khách
            Assert.Equal(secondId, (await db.Set<UserAddress>().AsNoTracking().SingleAsync(x => x.UserId == CustomerId && x.IsDefault)).Id);
        }

        await app.RunAsync(sp => Addresses(sp).ToggleUserAddressDefaultAsync(firstId));

        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Addresses(sp).DeleteUserAddressByIdAsync(firstId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Addresses(sp).ToggleUserAddressDefaultAsync(secondId)));

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => Addresses(sp).DeleteUserAddressByIdAsync(firstId));

        await using (var db = app.CreateDbContext())
        {
            Assert.False(await db.Set<UserAddress>().AnyAsync(x => x.Id == firstId));
            // Xóa địa chỉ mặc định → một địa chỉ còn lại thành mặc định
            Assert.Single(await db.Set<UserAddress>().AsNoTracking().Where(x => x.UserId == CustomerId && x.IsDefault).ToListAsync());
        }

        app.ActAs(AdminId, "Admin");
        Assert.NotEmpty(await app.RunAsync(sp => Addresses(sp).GetUserAddressesByUserIdAsync(CustomerId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Addresses(sp).GetUserAddressesByUserIdAsync(999_999)));
        Assert.NotNull(first);
        Assert.NotNull(second);
    }

    [Fact]
    public async Task Warehouse_create_with_a_ward_outside_the_province_is_a_400()
    {
        await using var app = new AppHarness();
        var l = await SeedLocationsAsync(app);
        app.ActAs(AdminId, "Admin");

        var error = await Assert.ThrowsAsync<BadRequestException>(async () =>
        {
            var token = await PreviewAsync(app);
            await app.RunAsync(sp => sp.GetRequiredService<IWarehouseService>().CreateAsync(new CreateWarehouseDto
            {
                WarehouseName = "Kho test",
                AddressDetail = "1 Kho",
                CountryId = l.CountryId,
                ProvinceId = l.ProvinceId,
                WardId = l.OtherProvinceWardId,
                PreviewToken = token,
                IsActive = true
            }));
        });
        Assert.Equal("Phường/xã không thuộc tỉnh/thành đã chọn.", error.Message);
    }

    // Kho dùng cùng AddressInputService: tạo lấy tọa độ preview; sửa đổi địa chỉ bắt buộc preview mới,
    // sửa tên/trạng thái không cần preview và không đổi tọa độ; preview chỉ dùng một lần
    [Fact]
    public async Task Warehouse_create_and_update_confirm_location_through_the_shared_service()
    {
        await using var app = new AppHarness();
        var l = await SeedLocationsAsync(app);
        app.ActAs(AdminId, "Admin");
        var warehouses = (IServiceProvider sp) => sp.GetRequiredService<IWarehouseService>();

        var createToken = await PreviewAsync(app);
        var created = await app.RunAsync(sp => warehouses(sp).CreateAsync(new CreateWarehouseDto
        {
            WarehouseName = "Kho Bến Thành", AddressDetail = "1 Kho", CountryId = l.CountryId,
            ProvinceId = l.ProvinceId, WardId = l.WardId, PreviewToken = createToken, IsActive = true
        }));
        int id;
        await using (var db = app.CreateDbContext())
        {
            var row = await db.Set<Warehouse>().AsNoTracking().SingleAsync(x => x.WarehouseName == "Kho Bến Thành");
            id = row.Id;
            Assert.Equal((10.772, 106.698), (row.Latitude, row.Longitude));
            Assert.Equal(GeocodingSource.Mapbox, row.GeocodingSource);
        }
        Assert.NotNull(created);
        // s15i: tên địa danh có trong kết quả tạo / chi tiết / danh sách (trước luôn null: thiếu Include)
        Assert.Equal(("Thành phố Hồ Chí Minh", "Phường Bến Thành", "Vietnam"), (created.ProvinceName, created.WardName, created.CountryName));
        Assert.Equal("Phường Bến Thành", (await app.RunAsync(sp => warehouses(sp).GetByIdAsync(id))).WardName);
        Assert.Equal("Thành phố Hồ Chí Minh", (await app.RunAsync(sp => warehouses(sp).GetAllAsync())).Single(x => x.WarehouseID == id).ProvinceName);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => warehouses(sp).GetByIdAsync(999_999)));

        UpdateWarehouseDto Update(string detail, Guid? token, double? lat = null, double? lng = null) => new()
        {
            WarehouseName = "Kho Bến Thành 2", AddressDetail = detail, CountryId = l.CountryId,
            ProvinceId = l.ProvinceId, WardId = l.WardId, PreviewToken = token, Latitude = lat, Longitude = lng, IsActive = true
        };

        // Không đổi địa chỉ: không cần preview, tọa độ giữ nguyên
        await app.RunAsync(sp => warehouses(sp).UpdateAsync(id, Update("1 Kho", null)));
        // Đổi địa chỉ: thiếu preview → 400; preview đã dùng → 400; preview không chắc chắn + chọn trên bản đồ → lưu tọa độ chọn
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => warehouses(sp).UpdateAsync(id, Update("2 Kho", null))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => warehouses(sp).UpdateAsync(id, Update("2 Kho", createToken))));
        var manualToken = await PreviewAsync(app, reliable: false);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => warehouses(sp).UpdateAsync(id, Update("2 Kho", manualToken))));
        await app.RunAsync(sp => warehouses(sp).UpdateAsync(id, Update("2 Kho", manualToken, 10.8, 106.7)));

        await using (var db = app.CreateDbContext())
        {
            var row = await db.Set<Warehouse>().AsNoTracking().SingleAsync(x => x.Id == id);
            Assert.Equal(("Kho Bến Thành 2", "2 Kho", 10.8, 106.7), (row.WarehouseName, row.AddressDetail, row.Latitude, row.Longitude));
            Assert.Equal(GeocodingSource.Manual, row.GeocodingSource);
        }
    }

    // Quy tắc user 2026-10-22: kho phải có tọa độ (hỏa tốc tính khoảng cách kho → khách). Kho seed chưa có tọa độ:
    // sửa mà không preview → 400 dù địa chỉ không đổi; preview → lưu tọa độ; sau đó sửa tên không cần preview.
    // Kho đã có tọa độ vẫn có thể gửi preview mới để chỉnh vị trí mà không đổi địa chỉ.
    [Fact]
    public async Task Warehouse_without_coordinates_must_be_geocoded_on_its_next_update()
    {
        await using var app = new AppHarness();
        var l = await SeedLocationsAsync(app);
        await using (var db = app.CreateDbContext())
        {
            var seeded = await db.Set<Warehouse>().SingleAsync(x => x.Id == 1);
            (seeded.ProvinceId, seeded.WardId, seeded.AddressDetail) = (l.ProvinceId, l.WardId, "1 Kho");
            await db.SaveChangesAsync();
            Assert.Null(seeded.Latitude);
        }
        app.ActAs(AdminId, "Admin");
        var warehouses = (IServiceProvider sp) => sp.GetRequiredService<IWarehouseService>();
        UpdateWarehouseDto Update(string name, Guid? token, double? lat = null, double? lng = null) => new()
        {
            WarehouseName = name, AddressDetail = "1 Kho", CountryId = l.CountryId,
            ProvinceId = l.ProvinceId, WardId = l.WardId, PreviewToken = token, Latitude = lat, Longitude = lng, IsActive = true
        };

        var error = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => warehouses(sp).UpdateAsync(1, Update("Kho 1", null))));
        Assert.Contains("chưa có tọa độ", error.Message);

        var token = await PreviewAsync(app);
        var saved = await app.RunAsync(sp => warehouses(sp).UpdateAsync(1, Update("Kho 1", token)));
        Assert.Equal((10.772, 106.698, true), (saved.Latitude, saved.Longitude, saved.IsActive));
        await app.RunAsync(sp => warehouses(sp).UpdateAsync(1, Update("Kho 1 mới", null)));

        // Chỉnh vị trí bằng bản đồ khi địa chỉ không đổi
        var manual = await PreviewAsync(app, reliable: false);
        await app.RunAsync(sp => warehouses(sp).UpdateAsync(1, Update("Kho 1 mới", manual, 10.7301, 106.7215)));

        await using var check = app.CreateDbContext();
        var row = await check.Set<Warehouse>().AsNoTracking().SingleAsync(x => x.Id == 1);
        Assert.Equal(("Kho 1 mới", 10.7301, 106.7215, GeocodingSource.Manual), (row.WarehouseName, row.Latitude, row.Longitude, row.GeocodingSource));
    }

    // s15i: địa chỉ đầu tiên luôn là mặc định; sửa người nhận / SĐT không cần geocode lại (giữ tọa độ); đổi địa chỉ hoặc
    // địa chỉ chưa có tọa độ thì bắt buộc preview (RelocationRules — cùng luật với kho); địa chỉ người khác 404
    [Fact]
    public async Task First_address_is_default_and_only_address_changes_need_a_new_geocode()
    {
        await using var app = new AppHarness();
        var l = await SeedLocationsAsync(app);
        await using (var db = app.CreateDbContext())
        {
            db.RemoveRange(db.Set<UserAddress>().Where(x => x.UserId == CustomerId));
            await db.SaveChangesAsync();
        }
        app.ActAs(CustomerId, "Customer");

        await app.RunAsync(async sp => await Addresses(sp).CreateAsync(Dto(l, await PreviewAsync(app), isDefault: false)));
        int id;
        await using (var db = app.CreateDbContext())
        {
            var only = await db.Set<UserAddress>().AsNoTracking().SingleAsync(x => x.UserId == CustomerId);
            Assert.True(only.IsDefault);
            id = only.Id;
        }

        UpdateUserAddressDto Update(string receiver, string detail, Guid? token, double? lat = null, double? lng = null) => new()
        {
            ReceiverName = receiver, ReceiverPhone = "0901234567", CountryId = l.CountryId, ProvinceId = l.ProvinceId, WardId = l.WardId,
            AddressDetail = detail, IsDefault = true, PreviewToken = token, Latitude = lat, Longitude = lng
        };

        // Chỉ đổi người nhận: không cần preview, tọa độ giữ nguyên
        Assert.True(await app.RunAsync(sp => Addresses(sp).UpdateAsync(id, Update("Người nhận mới", "12 Lê Lợi", null))));
        // Đổi địa chỉ: thiếu preview → 400; có preview (chọn trên bản đồ) → tọa độ mới
        var error = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Addresses(sp).UpdateAsync(id, Update("Người nhận mới", "99 Hai Bà Trưng", null))));
        Assert.Contains("đã thay đổi", error.Message);
        var manual = await PreviewAsync(app, reliable: false);
        await app.RunAsync(sp => Addresses(sp).UpdateAsync(id, Update("Người nhận mới", "99 Hai Bà Trưng", manual, 10.78, 106.70)));

        await using (var db = app.CreateDbContext())
        {
            var row = await db.Set<UserAddress>().AsNoTracking().SingleAsync(x => x.Id == id);
            Assert.Equal(("Người nhận mới", "99 Hai Bà Trưng", 10.78, 106.70), (row.ReceiverName, row.AddressDetail, row.Latitude, row.Longitude));
            // Dữ liệu cũ chưa có tọa độ
            var tracked = await db.Set<UserAddress>().SingleAsync(x => x.Id == id);
            (tracked.Latitude, tracked.Longitude) = (null, null);
            await db.SaveChangesAsync();
        }

        error = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Addresses(sp).UpdateAsync(id, Update("Người nhận mới", "99 Hai Bà Trưng", null))));
        Assert.Contains("chưa có tọa độ", error.Message);
        await app.RunAsync(async sp => await Addresses(sp).UpdateAsync(id, Update("Người nhận mới", "99 Hai Bà Trưng", await PreviewAsync(app))));

        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Addresses(sp).UpdateAsync(id, Update("x", "99 Hai Bà Trưng", null))));
    }
}
