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

var builder = WebApplication.CreateBuilder(args);
//config easyPost api call
builder.Services.AddHttpClient<EasyPostProvider>(client =>
{
    client.BaseAddress = new Uri("https://api.easypost.com/v2/");
});

//add context for taking out current user
builder.Services.AddHttpContextAccessor();
//add swagger
builder.Services.AddEndpointsApiExplorer();
//Add geocoding
builder.Services.AddGeocoding(
    builder.Configuration);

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
//dtoValidation
builder.Services.AddValidatorsFromAssemblyContaining<CreateBrandValidator>();
builder.Services.AddValidatorsFromAssemblyContaining<UpdateBrandValidator>();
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
builder.Services.AddDbContext<StoreDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")
    ));
//đăng ký DI cho jwtSetting và cloudinary(ko phải lấy data trong appsetting ra)
builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection("Jwt"));
builder.Services.Configure<CloudinarySettings>(builder.Configuration.GetSection("CloudinarySettings"));
builder.Services.AddControllers();

//Mapping
builder.Services.AddAutoMapper(
    _ => { },
    typeof(CategoryProfile).Assembly,
    typeof(OrderProfile).Assembly
);
//background service
builder.Services.AddSingleton<IImageDeletionQueue, ImageDeletionQueue>();
builder.Services.AddHostedService<ImageDeletionWorker>();
// Repositories
builder.Services.AddScoped<IWarehouseRepository,
    WarehouseRepository>();
builder.Services.AddScoped<ICancelRequestRepository, CancelRequestRepository>();
builder.Services.AddScoped<IProductVariantValueRepository, ProductVariantValueRepository>();
builder.Services.AddScoped<IShipmentTrackingEventsRepository,ShipmentTrackingEventsRepository>();
builder.Services.AddScoped<IAuthRepository, AuthRepository>();
builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();
builder.Services.AddScoped<IOptionValueRepository, OptionValueRepository>();
builder.Services.AddScoped<IProductImageRepository, ProductImageRepository>();
builder.Services.AddScoped<IProductOptionRepository, ProductOptionRepository>();
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped<IProductVariantRepository, ProductVariantRepository>();
builder.Services.AddScoped<ICountriesRepository, CountriesRepository>();
builder.Services.AddScoped<IFirstLocationRepository, FirstLocationUnitRepository>();
builder.Services.AddScoped<ISecondLocationRepository, SecondLocationUnitRepository>();
builder.Services.AddScoped<IPaymentMethodRepository, PaymentMethodRepository>();
builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();
builder.Services.AddScoped<IPaymentTransactionRepository, PaymentTransactionRepository>();
builder.Services.AddScoped<IShipmentMethodRepository, ShipmentMethodRepository>();
builder.Services.AddScoped<IShipmentProviderRepository, ShipmentProviderRepository>();
builder.Services.AddScoped<IShipmentRepository, ShipmentRepository>();
builder.Services.AddScoped<ICancelRequestRepository, CancelRequestRepository>();
builder.Services.AddScoped<ICartItemRepository, CartItemRepository>();
builder.Services.AddScoped<ICartRepository, CartRepository>();
builder.Services.AddScoped<IInventoryTransactionRepository, InventoryTransactionRepository>();
builder.Services.AddScoped<IOrderItemRepository, OrderItemRepository>();
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IProvinceRepository, ProvinceRepository>();
builder.Services.AddScoped<IRoleRepository, RoleRepository>();
builder.Services.AddScoped<IStockRepository, StockRepository>();
builder.Services.AddScoped<IUserAddressRepository, UserAddressRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IWardRepository, WardRepository>();
builder.Services.AddScoped<IWarehouseRepository, WarehouseRepository>();
builder.Services.AddScoped<IOrderAllocationRepository, OrderAllocationRepository>();
builder.Services.AddScoped(typeof(IBaseRepository<>), typeof(BaseRepository<>));
// Services
builder.Services.AddScoped<ICancelRequestService, CancelRequestService>();
builder.Services.AddScoped<IWarehouseService,
    WarehouseService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<ICloudStorageService, CloudStorageService>();
builder.Services.AddScoped<IImageService, ImageService>();
builder.Services.AddScoped<IOptionValueService, OptionValueService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IProductOptionService, ProductOptionService>();
builder.Services.AddScoped<IProductVariantService, ProductVariantService>();
builder.Services.AddScoped<IRoleService, RoleService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<ILocationService, LocationService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IShippingAllocationService, ShippingAllocationService>();
builder.Services.AddScoped<IShippingService, ShippingService>();
builder.Services.AddScoped<IUserAddressService, UserAddressService>();
builder.Services.AddScoped<ICartService, CartService>();

// Unit of Work
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

//lấy data trong appsetting.
var jwtSettings = builder.Configuration
    .GetSection("Jwt")
    .Get<JwtSettings>();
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
        });

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider
        .GetRequiredService<StoreDbContext>();
    await CountriesSeeder.SeedAsync(context);
    await VietnamLocationSeeder.SeedAsync(context);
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

app.UseMiddleware<ExceptionMiddleware>();
app.UseHttpsRedirection();
//kiểm tra user có hợp lệ ko qua mỗi request(jwt check)
app.UseAuthentication();
//kiểm tra có được phép vào trang trong mỗi lần request ko
app.UseAuthorization();
app.MapControllers();



app.Run();

