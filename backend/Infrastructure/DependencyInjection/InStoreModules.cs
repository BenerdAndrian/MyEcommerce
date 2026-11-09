// Bán tại cửa hàng (Stores, POS, F&B, bếp, phục vụ tại bàn) không có trong bản chỉ bán online:
// lõi dùng các bản mặc định "không dùng" đã đăng ký sẵn (không cửa hàng, không quầy, không bàn).
public static class InStoreModules
{
    public static IServiceCollection AddInStoreModules(this IServiceCollection services, bool workersEnabled) => services;

    public static readonly string[] QueryTokenHubPaths = [];

    public static WebApplication MapInStoreHubs(this WebApplication app) => app;
}
