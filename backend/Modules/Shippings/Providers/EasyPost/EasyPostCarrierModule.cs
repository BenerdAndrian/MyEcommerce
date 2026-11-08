using System.Text;

// EasyPost (quốc tế) đăng ký ở một chỗ; webhook là controller trong cùng thư mục. Chưa có nguồn tracking đối soát / COD.
public static class EasyPostCarrierModule
{
    public static IServiceCollection AddEasyPostCarrier(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient<EasyPostProvider>(client =>
        {
            client.BaseAddress = new Uri("https://api.easypost.com/v2/");

            // EasyPost dùng Basic auth với API key làm username; key lấy từ
            // configuration/user-secrets ("EasyPost:ApiKey"), không commit vào repo
            var easyPostApiKey = configuration["EasyPost:ApiKey"];

            if (!string.IsNullOrWhiteSpace(easyPostApiKey))
            {
                client.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue(
                        "Basic",
                        Convert.ToBase64String(Encoding.UTF8.GetBytes(easyPostApiKey + ":")));
            }
        });

        services.AddScoped<IShippingProvider>(sp => sp.GetRequiredService<EasyPostProvider>());
        return services;
    }
}
