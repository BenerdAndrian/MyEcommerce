using System.Text;
using AutoMapper;
using ef;
using FluentValidation;
using InteractHub.Api.Infrastructure.Redis;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using StackExchange.Redis;
using Infrastructure.Geocoding;
using Infrastructure.Storage.Contracts;
using Checkout;
using Ecommerce.Application.Interfaces.Services;
using Ecommerce.Application.Services;
using Ecommerce.Application.Features.Shipping.Shipments;
using Features.Catalog.Products.Contracts;
using Features.Catalog.Products.Services;
using Features.Marketing.Campaigns.Contracts;
using Features.Comments.Contracts;
using InteractHub.Api.Services;
using es.Services;
using YourProject.Features.Shipping.Allocation;

var builder = WebApplication.CreateBuilder(args);


//cấu hình rediscache
var redisSettings =
    builder.Configuration
        .GetSection("RedisSettings")
        .Get<RedisSettings>()!;

var options = new ConfigurationOptions
{
    Password = redisSettings.Password,
    AbortOnConnectFail = false
};

options.EndPoints.Add(
    redisSettings.Host,
    redisSettings.Port);

builder.Services.AddSingleton<IConnectionMultiplexer>(
    ConnectionMultiplexer.Connect(options));

builder.Services.AddSingleton<IRedisService, RedisService>();
//cấu hình swagger nhận token để test api cần authorize
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "JWT Authorization header using the Bearer scheme."
    });

    options.AddSecurityRequirement(document =>
        new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = []
        });
});

//khai báo db connection, defaultConnection lấy trong appSetting
builder.Services.AddDbContext<StoreDbContext>((sp, options) =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")
    )
    // Thay đổi trạng thái entity → sự kiện trong outbox, cùng SaveChanges (Common/Events)
    .AddInterceptors(sp.GetRequiredService<DomainEventOutboxInterceptor>(), sp.GetRequiredService<AfterCommitInterceptor>(),
        sp.GetRequiredService<OrderAuditInterceptor>()));
// Controller + validator FluentValidation + hợp đồng ngày giờ UTC (Infrastructure/Web/UtcDateTime.cs)
builder.Services.AddApiControllers();

// Service/repository/worker của ứng dụng (Infrastructure/DependencyInjection)
builder.Services.AddApplicationServices(builder.Configuration);

// CORS theo cấu hình, health check, rate limit, header proxy (Infrastructure/Web/WebHardening.cs)
builder.Services.AddWebHardening(builder.Configuration);


// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

//lấy data trong appsetting.
var jwtSettings = builder.Configuration
    .GetSection("Jwt")
    .Get<JwtSettings>();

// Thiếu cấu hình bắt buộc: dừng ngay với thông báo rõ (trước đây NullReference khó hiểu lúc khởi động)
if (string.IsNullOrWhiteSpace(jwtSettings?.Key) || Encoding.UTF8.GetByteCount(jwtSettings.Key) < 32)
    throw new InvalidOperationException("Thiếu Jwt:Key (tối thiểu 32 byte) trong user-secrets / biến môi trường.");
if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("DefaultConnection")))
    throw new InvalidOperationException("Thiếu ConnectionStrings:DefaultConnection trong user-secrets / biến môi trường.");
//nơi verify token (so sánh client token với key của server)
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwtSettings?.Issuer,
                ValidAudience = jwtSettings?.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Key))
            };
            // WebSocket/SSE không gửi được header Authorization: SignalR client gửi token qua ?access_token=
            options.Events = new JwtBearerEvents
            {
                // Đổi/đặt lại mật khẩu → token phát trước đó bị từ chối (s15)
                OnTokenValidated = SecurityStampValidator.OnTokenValidated,
                OnMessageReceived = context =>
                {
                    var token = context.Request.Query["access_token"];
                    if (!string.IsNullOrEmpty(token) && (context.HttpContext.Request.Path.StartsWithSegments(NotificationHub.Path)
                                                         || context.HttpContext.Request.Path.StartsWithSegments(KitchenHub.Path)
                                                         || context.HttpContext.Request.Path.StartsWithSegments(ChatHub.Path)))
                        context.Token = token;
                    return Task.CompletedTask;
                }
            };
        });

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider
        .GetRequiredService<StoreDbContext>();
    // Countries được seed bằng migration (CountrySeedData); tỉnh/xã VN seed lúc chạy nếu trống
    await VietnamLocationSeeder.SeedAsync(context);

    // Mẫu lý do phổ biến (nhân viên + báo cáo) cho nơi dùng chưa có mẫu nào; mọi môi trường (s15k)
    var reasonTemplates = await DefaultReasonTemplates.SeedAsync(context, DateTime.UtcNow);
    if (reasonTemplates > 0)
        app.Logger.LogInformation("Đã thêm {Count} mẫu lý do mặc định.", reasonTemplates);

    // Môi trường thật (s15c): không chạy trên DB còn dữ liệu demo; tạo Admin đầu tiên từ Bootstrap:Admin nếu chưa có
    await ProductionBootstrap.EnsureNoDemoDataAsync(context, app.Configuration, app.Environment.IsDevelopment());
    await ProductionBootstrap.EnsureAdminAsync(context,
        app.Configuration.GetSection(BootstrapAdminOptions.SectionName).Get<BootstrapAdminOptions>(),
        app.Logger, app.Environment.IsDevelopment());

    // User demo seed bị khoá đăng nhập; chỉ Development mới mở bằng mật khẩu trong user-secrets
    if (app.Environment.IsDevelopment())
    {
        var unlocked = await DemoUserPasswordSeeder.SeedAsync(
            context, app.Configuration[DemoUserPasswordSeeder.ConfigKey]);
        if (unlocked > 0)
            app.Logger.LogInformation("Đã đặt mật khẩu dev cho {Count} user demo.", unlocked);

        // Cấu hình vận chuyển dev từ "DevSeed:Shipping" (không có section → không làm gì)
        var shippingSeed = await DevelopmentShippingConfigSeeder.SeedAsync(
            scope.ServiceProvider,
            app.Configuration.GetSection(DevelopmentShippingConfigSeeder.SectionName).Get<DevSeedShippingOptions>(),
            app.Environment.IsDevelopment());
        app.Logger.LogInformation("DevSeed:Shipping: {Report}.", shippingSeed);
    }
}

app.MapGet("/test", () => "Backend is working");
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
{
    options.EnablePersistAuthorization();
});
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Sau reverse proxy: IP/scheme thật của client (chỉ khi khai báo ReverseProxy:KnownProxies)
app.UseForwardedHeadersIfConfigured();
app.UseMiddleware<ExceptionMiddleware>();
app.UseHstsOutsideDevelopment();
app.UseHttpsRedirection();
// Origin được phép lấy từ Cors:AllowedOrigins (rỗng = chỉ same-origin)
app.UseCors(CorsSettings.PolicyName);
//kiểm tra user có hợp lệ ko qua mỗi request(jwt check)
app.UseAuthentication();
//kiểm tra có được phép vào trang trong mỗi lần request ko
app.UseAuthorization();
// Sau authentication để giới hạn theo user (payment link, lệnh provider)
app.UseRateLimiter();
app.MapHealthEndpoints();
app.MapControllers();
app.MapHub<NotificationHub>(NotificationHub.Path);
app.MapHub<KitchenHub>(KitchenHub.Path);
app.MapHub<StoreHub>(StoreHub.Path);
app.MapHub<GuestHub>(GuestHub.Path);
app.MapHub<ChatHub>(ChatHub.Path);



app.Run();

