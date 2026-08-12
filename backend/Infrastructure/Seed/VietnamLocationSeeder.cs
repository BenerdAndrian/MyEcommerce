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

        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Data",
            "Vietnam",
            "vietnam-locations.json"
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
                ProvinceId = int.Parse(provinceDto.Code),
                FullName = provinceDto.FullName,
                Wards = new List<Ward>()
            };

            foreach (var wardDto in provinceDto.Wards)
            {
                province.Wards.Add(new Ward
                {
                    WardId = int.Parse(wardDto.Code),
                    FullName = wardDto.FullName,
                    ProvinceId = wardDto.ProvinceCode
                });
            }

            context.Provinces.Add(province);
        }

        await context.SaveChangesAsync();
    }
}