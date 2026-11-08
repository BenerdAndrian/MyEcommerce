using Microsoft.Extensions.Options;

// Mọi thứ của GHN đăng ký ở một chỗ: adapter (báo giá / mua / hủy / giao lại), nguồn tracking + COD cho các worker đối soát.
// Webhook là controller trong cùng thư mục. Thêm hãng mới = một thư mục như thế này + một dòng Add<Hãng>Carrier().
public static class GhnCarrierModule
{
    public static IServiceCollection AddGhnCarrier(this IServiceCollection services, IConfiguration configuration)
    {
        // Token/ShopId/WebhookToken từ user-secrets section "GHN"; mặc định staging.
        // Header Token/ShopId gắn theo từng request (ShopId theo kho), không đặt ở DefaultRequestHeaders.
        services.Configure<GhnOptions>(configuration.GetSection(GhnOptions.SectionName));
        services.AddHttpClient<GhnProvider>((sp, client) =>
        {
            var ghn = sp.GetRequiredService<IOptions<GhnOptions>>().Value;

            if (Uri.TryCreate(ghn.BaseUrl, UriKind.Absolute, out var baseUri))
                client.BaseAddress = baseUri;

            // Không retry tự động: tạo đơn có client_order_code nên retry an toàn chỉ khi có chủ đích
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(ghn.TimeoutSeconds, 5, 100));
        });

        services.AddScoped<IShippingProvider>(sp => sp.GetRequiredService<GhnProvider>());
        // Giao thất bại: GHN cho yêu cầu giao lại / cho hoàn
        services.AddScoped<ICarrierFailedDeliveryActions>(sp => sp.GetRequiredService<GhnProvider>());
        services.AddScoped<ICarrierTrackingSource, GhnTrackingSource>();
        services.AddScoped<ICarrierCodSource, GhnCodSource>();
        return services;
    }
}
