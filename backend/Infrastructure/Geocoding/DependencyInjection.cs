using Infrastructure.Geocoding.Mapbox;
using Infrastructure.Geocoding.Preview;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Geocoding;

public static class DependencyInjection
{
    // Geocoding: provider (Mapbox) qua GeoCodingProviderFactory,
    // preview lưu tạm trong Redis để user xác nhận vị trí.
    public static IServiceCollection AddGeocoding(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<MapboxOptions>(
            configuration.GetSection(
                MapboxOptions.SectionName));

        services.Configure<GeocodingOptions>(
            configuration.GetSection("Geocoding"));

        services.AddHttpClient<IGeoCodingProvider, MapboxGeocodingService>(
            (IServiceProvider serviceProvider, HttpClient client) =>
            {
                var options =
                    configuration
                        .GetSection(MapboxOptions.SectionName)
                        .Get<MapboxOptions>();

                client.BaseAddress =
                    new Uri(options?.BaseUrl
                        ?? "https://api.mapbox.com/");

                client.Timeout =
                    TimeSpan.FromSeconds(10);
            });

        services.AddScoped<GeoCodingProviderFactory>();
        services.AddScoped<IGeocodingPreviewStore, RedisGeocodingPreviewStore>();
        services.AddScoped<IAddressGeoCodingService, AddressGeocodingService>();

        return services;
    }
}
