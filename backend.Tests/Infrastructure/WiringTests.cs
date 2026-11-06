using AutoMapper;
using ef;
using InteractHub.Api.Infrastructure.Redis;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace backend.Tests.Infrastructure;

public class WiringTests
{
    // Giống Program.cs (host web thật cung cấp các service của ASP.NET), nhưng không chạy app,
    // không kết nối Redis/SQL Server và không chạy seeder
    private static WebApplicationBuilder CreateBuilder()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development"
        });
        builder.Logging.ClearProviders().AddConsole();

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "test-key-test-key-test-key-test-key-1234"
        });

        builder.Host.UseDefaultServiceProvider(o =>
        {
            // Mọi dependency của mọi service (kể cả controller, hosted service) phải đăng ký;
            // singleton không được giữ service scoped
            o.ValidateOnBuild = true;
            o.ValidateScopes = true;
        });

        builder.Services.AddSingleton<IConnectionMultiplexer>(_ => throw new InvalidOperationException("no redis in tests"));
        builder.Services.AddSingleton<IRedisService, RedisService>();
        builder.Services.AddDbContext<StoreDbContext>(o => o.UseSqlite("Data Source=:memory:"));

        builder.Services.AddControllers()
            .AddApplicationPart(typeof(OrderController).Assembly)
            .AddControllersAsServices();

        builder.Services.AddApplicationServices(builder.Configuration);

        return builder;
    }

    [Fact]
    public async Task Every_registered_service_controller_and_worker_can_be_constructed()
    {
        await using var app = CreateBuilder().Build();

        Assert.NotNull(app.Services);
    }

    // ValidateOnBuild không kiểm tra được đăng ký dạng factory (typed HttpClient, sp => ...): phải resolve
    // thật. Session 6: EasyPostProvider thiếu constructor HttpClient → checkout/worker 500 khi chạy app.
    [Fact]
    public async Task Every_factory_registered_service_can_be_resolved()
    {
        var builder = CreateBuilder();
        var factoryServiceTypes = builder.Services
            .Where(x => x.ImplementationFactory != null && !x.ServiceType.ContainsGenericParameters)
            .Select(x => x.ServiceType)
            .Distinct()
            .ToList();
        await using var app = builder.Build();
        using var scope = app.Services.CreateScope();

        var failures = new List<string>();
        foreach (var serviceType in factoryServiceTypes)
        {
            try
            {
                scope.ServiceProvider.GetService(serviceType);
            }
            catch (Exception ex) when (!IsMissingRedis(ex))
            {
                failures.Add($"{serviceType.Name}: {ex.GetBaseException().Message}");
            }
            catch
            {
                // phụ thuộc Redis: test không có Redis (CreateBuilder)
            }
        }

        Assert.Empty(failures);
        Assert.Contains(scope.ServiceProvider.GetServices<IShippingProvider>(), x => x.ShippingCode == "EasyPost");
    }

    private static bool IsMissingRedis(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e.Message == "no redis in tests")
                return true;
        return false;
    }

    [Fact]
    public void AutoMapper_configuration_is_valid()
    {
        var builder = CreateBuilder();
        builder.Host.UseDefaultServiceProvider(o => o.ValidateOnBuild = false);
        using var app = builder.Build();

        var mapper = app.Services.GetRequiredService<IMapper>();

        mapper.ConfigurationProvider.AssertConfigurationIsValid();
    }
}
