using Application.Common.Geocoding;
using Infrastructure.Geocoding.Mapbox;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Geocoding;

public static class DependencyInjection
{
    public static IServiceCollection AddGeocoding(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<MapboxOptions>(
            configuration.GetSection(
                MapboxOptions.SectionName));

        services.AddHttpClient<IGeocodingService, MapboxGeocodingService>(
            (serviceProvider, client) =>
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

        return services;
    }
}