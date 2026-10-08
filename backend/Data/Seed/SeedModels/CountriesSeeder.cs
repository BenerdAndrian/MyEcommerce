using System.Text.Json;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CountriesSeeder
{
    public static async Task SeedAsync(StoreDbContext context)
    {
        if(await context.Countries.AnyAsync()) return;
        var path = Path.Combine(AppContext.BaseDirectory,"Data","Seed","Countries","countries.json");
        var json = File.ReadAllText(path);
        var countries = JsonSerializer.Deserialize<List<NameSeederDto>>(json);
        if(countries == null) return;
        foreach(var country in countries)
        {
            var c = new Countries
            {
                CountryName = country.Name.CountryName
            };
            context.Countries.Add(c);
        }
        await context.SaveChangesAsync();
        
    }
}