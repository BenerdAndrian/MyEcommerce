using System.Text.Json;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

public static class VietnamLocationSeeder
{
   public static async Task SeedAsync(StoreDbContext context)
{
    if (await context.Provinces.AnyAsync())
        return;

    var vietnam = await context.Countries
        .FirstOrDefaultAsync(c => c.CountryName == "Vietnam");

    if (vietnam == null)
        throw new Exception("Không tìm thấy Việt Nam trong bảng Countries.");

    var path = Path.Combine(
        AppContext.BaseDirectory,
        "Data",
        "Seed",
        "Vietnam",
        "vietnam_locations.json"
    );

    var json = await File.ReadAllTextAsync(path);

    var provinces =
        JsonSerializer.Deserialize<List<ProvinceSeedDto>>(json);

    if (provinces == null)
        return;

    foreach (var provinceDto in provinces)
    {
        var province = new Province
        {
            CountryId = vietnam.CountryId,
            FullName = provinceDto.FullName
        };

        foreach (var wardDto in provinceDto.Wards)
        {
            province.Wards.Add(new Ward
            {
                FullName = wardDto.FullName
            });
        }

        context.Provinces.Add(province);
    }

    await context.SaveChangesAsync();
}
}