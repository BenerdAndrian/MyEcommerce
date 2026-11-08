using Microsoft.Extensions.Options;

// Lalamove (giao nhanh nội thành) đăng ký ở một chỗ: adapter + nguồn tracking cho worker đối soát; webhook là controller cùng thư mục.
// Chưa cấu hình ApiKey / ApiSecret → IsConfigured = false → không bao giờ được gọi (báo giá bỏ qua hãng này).
public static class LalamoveCarrierModule
{
    public static IServiceCollection AddLalamoveCarrier(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<LalamoveOptions>(configuration.GetSection(LalamoveOptions.SectionName));
        services.AddHttpClient<LalamoveProvider>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<LalamoveOptions>>().Value;
            if (Uri.TryCreate(options.BaseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var baseUri))
                client.BaseAddress = baseUri;
            // Không retry tự động: đặt đơn không có khóa chống trùng
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 5, 100));
        });

        services.AddScoped<IShippingProvider>(sp => sp.GetRequiredService<LalamoveProvider>());
        services.AddScoped<ICarrierTrackingSource, LalamoveTrackingSource>();
        return services;
    }
}
