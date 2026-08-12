using System.Text.Json;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CountriesSeeder
{
    private static async Task SeedAsync(StoreDbContext context)
    {
        if(context.Countries.AnyAsync() == null) return;
        var path = Path.Combine(AppContext.BaseDirectory,"Data","Seed","Countries","countries.json");
        var json = File.ReadAllText(path);
        var countries = JsonSerializer.Deserialize<List<CountrySeederDto>>(json);
        if(countries == null) return;
        foreach(var country in countries)
        {
            var c = new Countries
            {
                CountryName = country.CountryName
            };
            context.Countries.Add(c);
        }
        await context.SaveChangesAsync();
        
    }
}