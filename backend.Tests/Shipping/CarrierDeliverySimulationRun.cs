using backend.Tests.Fakes;
using ef;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace backend.Tests.Shipping;

// GIẢ LẬP SỰ KIỆN VẬN CHUYỂN trên DB dev (SQL Server từ user-secrets, chỉ localhost) — user duyệt s13 vì GHN staging
// không có API đưa đơn tới "delivered". Gọi đúng IShipmentTrackingService.ApplyCarrierTrackingUpdateAsync mà
// GhnWebhookController gọi SAU khi đã xác thực header/shop và đọc lại trạng thái từ GHN; phần xác thực đó KHÔNG chạy ở đây
// (đã có test riêng). Kết quả phải ghi là "giao hàng giả lập", không phải GHN xác nhận. Không gọi GHN/EasyPost.
// Chạy: CARRIER_SIM=1 CARRIER_SIM_CODES=L8RC79,L8RC7V CARRIER_SIM_STATUSES=InTransit,Delivered
//       dotnet test -c Release --no-restore --filter CarrierDeliverySimulationRun
public class CarrierDeliverySimulationRun(ITestOutputHelper output)
{
    private const string BackendUserSecretsId = "b7415983-3d09-46fa-8b84-d39ac58c3a34";

    [Fact]
    public async Task Apply_simulated_carrier_events_to_existing_tracking_codes()
    {
        if (Environment.GetEnvironmentVariable("CARRIER_SIM") != "1")
            return;

        var codes = Environment.GetEnvironmentVariable("CARRIER_SIM_CODES")!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var statuses = Environment.GetEnvironmentVariable("CARRIER_SIM_STATUSES")!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Enum.Parse<ShipmentStatus>)
            .ToList();

        var configuration = new ConfigurationBuilder().AddUserSecrets(BackendUserSecretsId).Build();
        var connectionString = configuration.GetConnectionString("DefaultConnection")!;
        var server = new SqlConnectionStringBuilder(connectionString).DataSource;
        Assert.True(server.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) || server.StartsWith("127.0.0.1"),
            "Refusing to simulate carrier events outside the local dev database");

        var services = new ServiceCollection();
        services.AddLogging(b => b.AddProvider(new OutputLoggerProvider(output)).SetMinimumLevel(LogLevel.Information));
        services.AddSingleton<IConfiguration>(configuration);
        services.AddHttpContextAccessor();
        services.AddDbContext<StoreDbContext>((sp, o) => o.UseSqlServer(connectionString).AddInterceptors(sp.GetRequiredService<DomainEventOutboxInterceptor>()));
        services.AddApplicationServices(configuration);
        services.RemoveAll<Microsoft.Extensions.Hosting.IHostedService>();
        services.RemoveAll<ICurrentUserService>();
        services.AddSingleton<ICurrentUserService>(new TestCurrentUser { UserId = 0, Role = "System" });

        await using var provider = services.BuildServiceProvider();

        foreach (var code in codes)
        {
            await using (var scope = provider.CreateAsyncScope())
            {
                // Chỉ mã vận đơn đã có trong hệ thống (không tạo dữ liệu mới)
                var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
                var known = await db.Set<OrderWarehouseShipmentParcelProvider>().AsNoTracking().AnyAsync(x => x.TrackingNumber == code);
                Assert.True(known, $"Tracking code {code} not found in the dev DB");
            }

            foreach (var status in statuses)
            {
                await using var scope = provider.CreateAsyncScope();
                var applied = await scope.ServiceProvider.GetRequiredService<IShipmentTrackingService>()
                    .ApplyCarrierTrackingUpdateAsync(new CarrierTrackingUpdate
                    {
                        TrackingCode = code,
                        Status = status,
                        Description = $"SIMULATED (dev, s13): {status}",
                        OccurredAt = DateTime.UtcNow
                    }, default);
                output.WriteLine($"{code} {status}: applied={applied}");
            }
        }
    }

    private sealed class OutputLoggerProvider(ITestOutputHelper output) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new OutputLogger(output, categoryName);
        public void Dispose() { }
    }

    private sealed class OutputLogger(ITestOutputHelper output, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            output.WriteLine($"[{logLevel}] {category}: {formatter(state, exception)}{(exception != null ? " " + exception.Message : "")}");
    }
}
