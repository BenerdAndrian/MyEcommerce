using System.Text;
using AutoMapper;
using FluentValidation;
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

// Đăng ký DI của ứng dụng (tách khỏi Program.cs để test kiểm tra được wiring bằng ValidateOnBuild).
// Program.cs vẫn lo phần hạ tầng: Redis, DbContext, controller, swagger, auth.
public static class ApplicationServiceRegistration
{
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Worker nền (hết hạn đơn, đối soát VNPay/hoàn tiền, outbox xóa ảnh, tỷ giá...). Nhiều instance: chỉ bật
        // trên 1 instance (BackgroundWorkers:Enabled=false ở các instance còn lại) — các worker an toàn khi chạy
        // trùng nhờ token/khóa nhưng sẽ gọi cổng/provider trùng lặp.
        var workersEnabled = configuration.GetValue("BackgroundWorkers:Enabled", true);

        //config easyPost api call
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

        // GHN (nội địa VN). Token/ShopId/WebhookToken từ user-secrets section "GHN"; mặc định staging.
        // Header Token/ShopId gắn theo từng request (ShopId theo kho), không đặt ở DefaultRequestHeaders.
        services.Configure<GhnOptions>(configuration.GetSection(GhnOptions.SectionName));
        services.AddHttpClient<GhnProvider>((sp, client) =>
        {
            var ghn = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<GhnOptions>>().Value;

            if (Uri.TryCreate(ghn.BaseUrl, UriKind.Absolute, out var baseUri))
                client.BaseAddress = baseUri;

            // Không retry tự động: tạo đơn có client_order_code nên retry an toàn chỉ khi có chủ đích
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(ghn.TimeoutSeconds, 5, 100));
        });

        //add context for taking out current user
        services.AddHttpContextAccessor();
        //add swagger
        services.AddEndpointsApiExplorer();
        //Add geocoding
        services.AddGeocoding(
            configuration);

        // Validator DTO (FluentValidation) của cả assembly; chạy bởi RequestValidationFilter (Program.cs).
        // Thông báo mặc định tiếng Việt (bản dịch có sẵn của FluentValidation).
        services.AddValidatorsFromAssemblyContaining<CreateBrandValidator>();
        ValidatorOptions.Global.LanguageManager.Culture = new System.Globalization.CultureInfo("vi");
        //đăng ký DI cho jwtSetting và cloudinary(ko phải lấy data trong appsetting ra)
        services.Configure<JwtSettings>(configuration.GetSection("Jwt"));
        services.Configure<CloudinarySettings>(configuration.GetSection("CloudinarySettings"));

        //Mapping
        services.AddAutoMapper(
            _ => { },
            typeof(CategoryProfile).Assembly,
            typeof(OrderProfile).Assembly
        );
        //background service
        // Xóa ảnh trên cloud: dùng DB outbox (ImageDeletionJob)
        if (workersEnabled) services.AddHostedService<ImageDeletionOutboxWorker>();
        // Repositories
        services.AddScoped<IWarehouseRepository,
            WarehouseRepository>();
        services.AddScoped<ICancelRequestRepository, CancelRequestRepository>();
        services.AddScoped<IProductVariantValueRepository, ProductVariantValueRepository>();
        services.AddScoped<IShipmentTrackingEventsRepository,ShipmentTrackingEventsRepository>();
        services.AddScoped<IAuthRepository, AuthRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IOptionValueRepository, OptionValueRepository>();
        services.AddScoped<IProductImageRepository, ProductImageRepository>();
        services.AddScoped<IProductOptionRepository, ProductOptionRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IProductVariantRepository, ProductVariantRepository>();
        services.AddScoped<ICountriesRepository, CountriesRepository>();
        services.AddScoped<IFirstLocationRepository, FirstLocationUnitRepository>();
        services.AddScoped<ISecondLocationRepository, SecondLocationUnitRepository>();
        services.AddScoped<IPaymentMethodRepository, PaymentMethodRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IPaymentTransactionRepository, PaymentTransactionRepository>();
        services.AddScoped<IShipmentMethodRepository, ShipmentMethodRepository>();
        services.AddScoped<IShipmentProviderRepository, ShipmentProviderRepository>();
        services.AddScoped<ICartItemRepository, CartItemRepository>();
        services.AddScoped<ICartRepository, CartRepository>();
        services.AddScoped<IInventoryTransactionRepository, InventoryTransactionRepository>();
        services.AddScoped<IOrderItemRepository, OrderItemRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IProvinceRepository, ProvinceRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IStockRepository, StockRepository>();
        services.AddScoped<IUserAddressRepository, UserAddressRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IWardRepository, WardRepository>();
        services.AddScoped(typeof(IBaseRepository<>), typeof(BaseRepository<>));
        // Services
        services.AddScoped<ICancelRequestService, CancelRequestService>();
        services.AddScoped<IWarehouseService,
            WarehouseService>();
        services.AddScoped<IAuthService, AuthService>();
        // Gia hạn phiên (refresh token, Auth:Session)
        services.Configure<SessionOptions>(configuration.GetSection(SessionOptions.SectionName));
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        // Tự phục vụ tài khoản (s15): token một lần + email; cache stamp phiên đăng nhập
        services.AddMemoryCache();
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.Configure<ResendOptions>(configuration.GetSection(ResendOptions.SectionName));
        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
        var emailProvider = EmailProviderSelection.Resolve(configuration["Email:Provider"],
            hasSmtpHost: !string.IsNullOrWhiteSpace(configuration["Smtp:Host"]),
            hasResendKey: !string.IsNullOrWhiteSpace(configuration["Resend:ApiKey"]));
        switch (emailProvider)
        {
            case EmailProvider.Smtp:
                services.AddSingleton<IEmailSender, SmtpEmailSender>();
                break;
            case EmailProvider.Resend:
                // Typed HttpClient: dùng lại kết nối (không cạn socket), timeout ngắn
                services.AddHttpClient<IEmailSender, ResendEmailSender>((sp, client) =>
                {
                    var resend = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ResendOptions>>().Value;
                    client.BaseAddress = new Uri(resend.BaseUrl);
                    client.Timeout = TimeSpan.FromSeconds(Math.Clamp(resend.TimeoutSeconds, 3, 60));
                });
                break;
            default:
                services.AddSingleton<IEmailSender, LogEmailSender>();
                break;
        }
        services.AddScoped<IAccountService, AccountService>();
        // s15v T2/T3: OTP qua SĐT — Otp:Provider = Log (chỉ Development) | ESms (eSMS.vn, ESms:Sandbox mặc định true); trống = chưa gửi được OTP
        services.Configure<OtpOptions>(configuration.GetSection(OtpOptions.SectionName));
        services.Configure<ESmsOptions>(configuration.GetSection(ESmsOptions.SectionName));
        services.AddScoped<IPhoneOtpService, PhoneOtpService>();
        services.AddScoped<IPhoneLoginService, PhoneLoginService>();
        var otpProvider = configuration[$"{OtpOptions.SectionName}:Provider"];
        if (string.Equals(otpProvider, "Log", StringComparison.OrdinalIgnoreCase))
        {
            var environment = configuration[HostDefaults.EnvironmentKey] ?? configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"] ?? Environments.Production;
            if (!string.Equals(environment, Environments.Development, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Otp:Provider = Log chỉ dùng ở Development (mã OTP nằm trong log).");
            services.AddSingleton<IOtpSender, LogOtpSender>();
        }
        else if (string.Equals(otpProvider, "ESms", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient<ESmsOtpSender>((sp, client) =>
            {
                var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ESmsOptions>>().Value;
                client.BaseAddress = new Uri(o.BaseUrl);
                client.Timeout = TimeSpan.FromSeconds(Math.Clamp(o.TimeoutSeconds, 2, 60));
            });
            services.AddTransient<IOtpSender>(sp => sp.GetRequiredService<ESmsOtpSender>());
        }
        else if (!string.IsNullOrWhiteSpace(otpProvider))
            throw new InvalidOperationException($"Otp:Provider '{otpProvider}' chưa có adapter.");
        services.AddScoped<IAccountStatusService, AccountStatusService>();
        // s15u: yêu cầu xóa tài khoản + thời gian chờ
        services.AddScoped<IAccountDeletionService, AccountDeletionService>();
        if (workersEnabled) services.AddHostedService<AccountDeletionWorker>();
        // Kiểm địa chỉ + xác nhận tọa độ dùng chung cho địa chỉ khách và kho (s15c)
        services.AddScoped<IAddressInputService, AddressInputService>();
        // Khách áp coupon bằng mã (s15c)
        services.AddScoped<ICouponCodeResolver, CouponCodeResolver>();
        // Báo cáo + thống kê Admin (s15c)
        services.Configure<StatisticsOptions>(configuration.GetSection(StatisticsOptions.SectionName));
        services.AddScoped<IStatisticsService, StatisticsService>();
        // Mua hàng / gia công (s15e P1, design/procurement.md)
        services.AddScoped<IPartnerService, PartnerService>();
        services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();
        services.AddScoped<IIncomingStockSource, PurchaseOrderIncomingStockSource>();
        // Thông tin shop in trên PO gửi đối tác (P5)
        services.Configure<StoreProfileOptions>(configuration.GetSection(StoreProfileOptions.SectionName));
        // Chứng từ mua hàng trên kho riêng tư (s15e P3b)
        services.Configure<PurchaseDocumentOptions>(configuration.GetSection(PurchaseDocumentOptions.SectionName));
        services.AddScoped<IPrivateDocumentStorage, CloudinaryPrivateDocumentStorage>();
        services.AddScoped<IPurchaseDocumentService, PurchaseDocumentService>();
        // Giá vốn bình quân (s15e P2)
        services.AddScoped<IVariantCostRepository, VariantCostRepository>();
        // Tích điểm hạng thành viên (s15e): handler sự kiện tự đăng ký; worker xét hạng hết kỳ
        services.AddScoped<ILoyaltyService, LoyaltyService>();
        // Mẫu option / thông số theo danh mục (O2)
        services.AddScoped<IOptionTemplateService, OptionTemplateService>();
        // s15r: add-on theo sản phẩm / danh mục (design/product-addons.md)
        services.AddScoped<IProductAddOnService, ProductAddOnService>();
        // s15v F&B 1d: tùy chọn chế biến (FB8), lõi dùng chung mọi ngành
        services.AddScoped<IModifierService, ModifierService>();
        services.AddScoped<ICartCheckoutLines, CartCheckoutLines>();
        services.AddScoped<IAddOnSelectionResolver, AddOnSelectionResolver>();
        services.AddScoped<IAddOnPackagingScope, AddOnPackagingScope>();
        services.AddScoped<IAddOnPackagingSpecs, AddOnPackagingSpecs>();
        services.AddScoped<IAddOnPackagingOverrideService, AddOnPackagingOverrideService>();
        services.AddScoped<IAfterSaleAddOnService, AfterSaleAddOnService>();
        services.AddScoped<ICartAddOnService, CartAddOnService>();
        // Sinh variant theo tổ hợp (O3)
        services.AddScoped<IVariantGeneratorService, VariantGeneratorService>();
        // Tra variant theo mã quét (P4)
        services.AddScoped<IVariantLookupService, VariantLookupService>();
        // Mã nội bộ + mã phụ (P4b)
        services.Configure<BarcodeOptions>(configuration.GetSection(BarcodeOptions.SectionName));
        services.AddScoped<IVariantBarcodeService, VariantBarcodeService>();
        if (workersEnabled) services.AddHostedService<LoyaltyWorker>();
        // Hóa đơn điện tử (P6): nhà cung cấp theo EInvoice:Provider; "Fake" chỉ ở Development (fail closed)
        services.Configure<EInvoiceOptions>(configuration.GetSection(EInvoiceOptions.SectionName));
        services.AddScoped<ISalesInvoiceService, SalesInvoiceService>();
        // OF9: mặc định ngày hóa đơn = lúc phát hành; module POS (nếu bật) đăng ký sau và thay bằng giờ bán offline
        services.AddScoped<IInvoiceSaleTime, NoInvoiceSaleTime>();
        services.AddScoped<EInvoiceProviderSelector>();
        // P2: webhook SePay (biến động số dư ngân hàng)
        services.Configure<SePayOptions>(configuration.GetSection(SePayOptions.SectionName));
        services.AddScoped<IBankTransferNotificationService, BankTransferNotificationService>();
        // Đối soát chủ động: nguồn giao dịch (SePay User API) + bộ đối soát; worker chỉ khi bật SePay:Poll:Enabled (mặc định tắt)
        services.Configure<BankTransferPollOptions>(configuration.GetSection(BankTransferPollOptions.SectionName));
        services.AddHttpClient<SePayTransactionSource>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(20);
            // User-Agent trung thực (tên ứng dụng): Cloudflare của SePay chặn client không tự giới thiệu
            client.DefaultRequestHeaders.UserAgent.ParseAdd("myProjectFullstack-backend/1.0 (+bank-transfer-reconcile)");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });
        services.AddScoped<IBankTransactionSource>(sp => sp.GetRequiredService<SePayTransactionSource>());
        services.AddScoped<IBankTransferReconciler, BankTransferReconciler>();
        services.AddScoped<IAwaitingBankTransfers, NoAwaitingBankTransfers>();
        if (workersEnabled && configuration.GetValue("SePay:Poll:Enabled", false)) services.AddHostedService<BankTransferReconcileWorker>();
        // E5: hóa đơn điều chỉnh / thay thế
        services.AddScoped<ISalesInvoiceAdjustmentService, SalesInvoiceAdjustmentService>();
        services.AddScoped<IInvoiceBuyerService, InvoiceBuyerService>();
        // I2: hồ sơ phát hành + diện pháp lý; E4: nhóm thuế
        services.AddScoped<IInvoiceIssuerProfileService, InvoiceIssuerProfileService>();
        // s15v E6a / E6e: chứng từ hồ sơ hóa đơn (kho riêng tư) + cảnh báo ngưỡng doanh thu hộ kinh doanh
        services.Configure<InvoiceIssuerDocumentOptions>(configuration.GetSection(InvoiceIssuerDocumentOptions.SectionName));
        services.AddScoped<IInvoiceIssuerDocumentService, InvoiceIssuerDocumentService>();
        services.AddScoped<IInvoiceRevenueThresholdService, InvoiceRevenueThresholdService>();
        if (workersEnabled) services.AddHostedService<InvoiceRevenueThresholdWorker>();
        services.AddScoped<ITaxCategoryService, TaxCategoryService>();
        var eInvoiceProvider = configuration[$"{EInvoiceOptions.SectionName}:Provider"];
        if (string.Equals(eInvoiceProvider, "Fake", StringComparison.OrdinalIgnoreCase))
        {
            var environment = configuration[HostDefaults.EnvironmentKey] ?? configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"] ?? Environments.Production;
            if (!string.Equals(environment, Environments.Development, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("EInvoice:Provider = Fake chỉ dùng ở Development (hóa đơn giả không có giá trị pháp lý).");
            services.AddSingleton<FakeEInvoiceProvider>();
            services.AddSingleton<IEInvoiceProvider>(sp => sp.GetRequiredService<FakeEInvoiceProvider>());
        }
        else if (!string.IsNullOrWhiteSpace(eInvoiceProvider))
            throw new InvalidOperationException($"EInvoice:Provider '{eInvoiceProvider}' chưa có adapter.");
        if (workersEnabled) services.AddHostedService<SalesInvoiceWorker>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<ICloudStorageService, CloudStorageService>();
        services.AddScoped<IImageService, ImageService>();
        services.AddScoped<IOptionValueService, OptionValueService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<IProductOptionService, ProductOptionService>();
        services.AddScoped<IProductVariantService, ProductVariantService>();
        services.AddScoped<IRoleService, RoleService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IUserNameLookup, UserNameLookup>();
        // Ảnh đại diện (2026-11-05): tự đổi / gỡ + xóa ảnh khi đóng tài khoản
        services.Configure<UserAvatarOptions>(configuration.GetSection(UserAvatarOptions.Section));
        services.AddScoped<IUserAvatarService, UserAvatarService>();
        services.AddScoped<IAccountDataAnonymizer, UserAvatarPrivacy>();
        services.AddScoped<HubCallerPrincipal>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<IInventoryService, InventoryService>();
        // F&B 3a: lô + hạn sử dụng — mặc định không có lô; module StockLots (AddStockLotsModule) thay bản thật
        services.AddScoped<IStockLotLedger, NoStockLots>();
        // s15v điều chuyển kho + bổ sung hàng + ngưỡng tồn (quyền theo kho: nhân viên kho; module cửa hàng thêm quản lý cửa hàng)
        services.AddScoped<IStockOperatorAccess, WarehouseStaffStockAccess>();
        services.AddScoped<IStockOperators, StockOperators>();
        services.AddScoped<IStockTransferService, StockTransferService>();
        // s15v KS1: chuyển đổi tồn một bước (hàng trơn → hàng khắc sẵn)
        services.AddScoped<IStockConversionService, StockConversionService>();
        // s15v HH2: nguồn hàng đang về một kho (điều chuyển; PO đăng ký ở Procurement) — thêm nguồn = thêm một IIncomingStockSource
        services.AddScoped<IIncomingStockSource, TransferIncomingStockSource>();
        // Điều chuyển qua nhà vận chuyển: vận đơn + nhận tracking (điểm mở rộng của ShipmentTrackingService)
        services.AddScoped<ITransferShippingService, TransferShippingService>();
        services.AddScoped<ICarrierTrackingTarget, TransferCarrierTrackingTarget>();
        services.AddScoped<IReplenishmentService, ReplenishmentService>();
        services.AddScoped<IStockLevelService, StockLevelService>();
        services.AddScoped<IReplenishmentSuggestionSource, LowStockSuggestionSource>();
        if (workersEnabled) services.AddHostedService<LowStockAlertWorker>();
        services.AddScoped<ILocationService, LocationService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IShippingAllocationService, ShippingAllocationService>();
        services.AddScoped<IUserAddressService, UserAddressService>();
        services.AddScoped<ICartService, CartService>();

        // ---- Đăng ký bổ sung (Phase B, 2026-10-13): các service/repository controller cần mà trước đây chưa đăng ký ----
        // Catalog
        services.AddScoped<IBrandRepository, BrandRepository>();
        services.AddScoped<IBrandService, BrandService>();
        services.AddScoped<IAttributeRepository, AttributeRepository>();
        services.AddScoped<IAttributeService, AttributeService>();
        services.AddScoped<IProductAttributeRepository, ProductAttributeRepository>();
        services.AddScoped<IProductAttributeService, ProductAttributeService>();
        services.AddScoped<IProductVariantSpecificationRepository, ProductVariantSpecificationRepository>();
        services.AddScoped<IProductVariantSpecificationService, ProductVariantSpecificationService>();
        services.AddScoped<IProductImageService, ProductImageService>();
        services.AddScoped<IProductTagRepository, ProductTagRepository>();
        services.AddScoped<ITagRepository, TagRepository>();
        services.AddScoped<ITagService, TagService>();
        services.AddScoped<IPackagingSpecRepository, PackagingSpecRepository>();
        services.AddScoped<IPackagingSpecService, PackagingSpecService>();

        // Image outbox
        services.AddScoped<IImageDeletionJobRepository, ImageDeletionJobRepository>();
        services.AddScoped<IImageDeletionJobService, ImageDeletionJobService>();

        // Campaign
        services.AddScoped<ICampaignRepository, CampaignRepository>();
        services.AddScoped<ICampaignImageRepository, CampaignImageRepository>();
        services.AddScoped<ICampaingPromotionRepository, CampaignPromotionRepository>();
        services.AddScoped<ICampaignImageService, CampaignImageService>();
        services.AddScoped<ICampaignService, CampaignService>();

        // Promotion / voucher / coupon
        services.AddScoped<IPromotionRepository, PromotionRepository>();
        services.AddScoped<IPromotionService, PromotionService>();
        services.AddScoped<IPromotionEngine, PromotionEngine>();
        // Quà tặng: phiên bản làm quà + tồn bán được + tên / ảnh (engine chọn phiên bản quà)
        services.AddScoped<IGiftVariantCatalog, GiftVariantCatalog>();
        // Ưu đãi đang chạy theo sản phẩm (nhãn trên thẻ sản phẩm, điều kiện trên trang sản phẩm)
        services.AddScoped<IProductOfferService, ProductOfferService>();
        // Voucher khách tự lưu (trang ưu đãi), mỗi người một lần, không vượt số lượt lưu
        services.AddScoped<IVoucherClaimService, VoucherClaimService>();
        services.AddScoped<PromotionChannelContext>();
        services.AddScoped<IOrderPromotionRecorder, OrderPromotionRecorder>();
        services.AddScoped<IVoucherRepository, VoucherRepository>();
        services.AddScoped<IUserVoucherRepository, UserVoucherRepository>();
        services.AddScoped<IPromotionVoucherRepository, PromotionVoucherRepository>();
        services.AddScoped<IVoucherService, VoucherService>();
        services.AddScoped<IPromotionCouponRepository, PromotionCouponRepository>();
        services.AddScoped<ICouponService, CouponService>();

        // Lượt dùng promotion (giữ chỗ -> dùng/trả) + vòng đời nhận hàng của item (section "AfterSales")
        services.Configure<AfterSalesWindowOptions>(configuration.GetSection(AfterSalesWindowOptions.SectionName));
        services.AddScoped<IPromotionUsageRepository, PromotionUsageRepository>();
        services.AddScoped<IPromotionUsageService, PromotionUsageService>();
        services.AddScoped<IOrderItemLifecycleService, OrderItemLifecycleService>();
        if (workersEnabled) services.AddHostedService<OrderItemFinalizationWorker>();

        // Cấu hình nghiệp vụ admin đổi được (timeout thanh toán, hạn after-sale): api/admin/business-settings
        services.AddScoped<IBusinessSettingsService, BusinessSettingsService>();

        // Hủy đơn online quá hạn chưa thanh toán (section "Orders:UnpaidOnline")
        services.Configure<UnpaidOrderOptions>(configuration.GetSection(UnpaidOrderOptions.SectionName));
        if (workersEnabled) services.AddHostedService<UnpaidOrderExpiryWorker>();
        if (workersEnabled) services.AddHostedService<AfterSalePaymentReconcileWorker>();

        // Payment (VNPay sandbox; TmnCode/HashSecret/ReturnUrl lấy từ section "VnPay" trong user-secrets)
        services.Configure<VnPayOptions>(configuration.GetSection(VnPayOptions.SectionName));
        // Thanh toán online qua IPaymentProvider (khóa = PaymentMethods.PaymentCode); thêm cổng = thêm adapter ở đây
        services.AddScoped<IPaymentProvider, VnPayPaymentProvider>();
        services.AddScoped<IPaymentProviderRegistry, PaymentProviderRegistry>();
        services.AddScoped<IOnlinePaymentService, OnlinePaymentService>();
        // Luật 65: Admin đóng tay khoản thanh toán kẹt (chưa trả / đã trả) + nhật ký
        services.AddScoped<IPaymentManualResolutionService, PaymentManualResolutionService>();
        services.AddScoped<IVnPayService, VnPayService>();
        // QueryDR (merchant_webapi) đối soát trước khi hủy đơn quá hạn; không retry tự động
        services.AddHttpClient<IVnPayQueryClient, VnPayQueryClient>((sp, client) =>
        {
            var vnPay = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<VnPayOptions>>().Value;
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(vnPay.ApiTimeoutSeconds, 1, 60));
        });

        // COD theo thị trường + provider vận chuyển (section "Payments:Cod")
        services.Configure<CodOptions>(configuration.GetSection(CodOptions.SectionName));
        services.AddScoped<ICodAvailabilityPolicy, CodAvailabilityPolicy>();
        // COD theo đơn: hãng từng kiện + hạn mức + khách bom hàng; số tiền thu theo kiện (design/cod.md)
        services.AddScoped<ICodEligibility, CodEligibility>();
        services.AddScoped<ICodRefusals, CodRefusals>();
        services.AddScoped<ICodAmounts, CodAmounts>();
        services.AddScoped<ICodCollections, CodCollections>();

        // Currency: tiền tệ order (section "Store") + tỷ giá admin nhập (section "ExchangeRates")
        services.AddSingleton(TimeProvider.System);
        services.Configure<StoreCurrencyOptions>(configuration.GetSection(StoreCurrencyOptions.SectionName));
        services.Configure<ExchangeRateOptions>(configuration.GetSection(ExchangeRateOptions.SectionName));
        services.AddScoped<IExchangeRateRepository, ExchangeRateRepository>();
        services.AddScoped<ICurrencyConverter, CurrencyConverter>();
        services.AddScoped<IExchangeRateService, ExchangeRateService>();
        // Tỷ giá tham khảo tự động (section "ExchangeRates:Refresh", mặc định tắt)
        services.Configure<ExchangeRateRefreshOptions>(configuration.GetSection(ExchangeRateRefreshOptions.SectionName));
        services.AddHttpClient<IExchangeRateProvider, OpenErApiExchangeRateProvider>((sp, client) =>
        {
            var refresh = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ExchangeRateRefreshOptions>>().Value;
            client.BaseAddress = new Uri(refresh.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(refresh.TimeoutSeconds, 1, 120) + 5);
        });
        services.AddScoped<IExchangeRateRefreshService, ExchangeRateRefreshService>();
        if (workersEnabled) services.AddHostedService<ExchangeRateRefreshWorker>();
        services.AddScoped<IShippingConfigService, ShippingConfigService>();
        services.AddScoped<IPaymentRefundService, PaymentRefundService>();
        // s15v TD: chuyển khoản hoàn tự động (chi hộ). Payouts:Provider trống = không chuyển tự động; "Fake" chỉ ở Development (fail closed)
        services.Configure<PayoutOptions>(configuration.GetSection(PayoutOptions.SectionName));
        services.AddScoped<PayoutProviderSelector>();
        services.AddScoped<IRefundPayoutService, RefundPayoutService>();
        var payoutProvider = configuration[$"{PayoutOptions.SectionName}:Provider"];
        if (string.Equals(payoutProvider, "Fake", StringComparison.OrdinalIgnoreCase))
        {
            var environment = configuration[HostDefaults.EnvironmentKey] ?? configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"] ?? Environments.Production;
            if (!string.Equals(environment, Environments.Development, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Payouts:Provider = Fake chỉ dùng ở Development (không chuyển tiền thật).");
            services.AddSingleton<FakePayoutProvider>();
            services.AddSingleton<IPayoutProvider>(sp => sp.GetRequiredService<FakePayoutProvider>());
        }
        else if (!string.IsNullOrWhiteSpace(payoutProvider))
            throw new InvalidOperationException($"Payouts:Provider '{payoutProvider}' chưa có adapter.");
        if (workersEnabled) services.AddHostedService<RefundPayoutWorker>();
        // Đối soát lệnh hoàn đã gửi cổng (chỉ QueryDR, không gửi lại)
        if (workersEnabled) services.AddHostedService<PaymentRefundReconcileWorker>();

        // Checkout
        services.AddScoped<ICheckoutService, CheckoutService>();
        // s15v O3-2: quầy đặt hộ khách (một request một khách)
        services.AddScoped<CounterCheckoutContext>();
        services.AddScoped<IGiftAvailability, GiftAvailability>();
        services.AddScoped<ICheckoutCalculationService, CheckoutCalculationService>();

        // Shipping
        services.AddScoped<IShippingProvider>(sp => sp.GetRequiredService<EasyPostProvider>());
        services.AddScoped<IShippingProvider>(sp => sp.GetRequiredService<GhnProvider>());
        // DF1: GHN hỗ trợ giao lại / cho hoàn khi giao thất bại
        services.AddScoped<ICarrierFailedDeliveryActions>(sp => sp.GetRequiredService<GhnProvider>());
        services.AddScoped<IShippingProviderFactory, ShippingProviderFactory>();
        services.AddScoped<IShippingProviderAvailability, ShippingProviderAvailability>();
        services.AddScoped<IShippingRateService, ShippingRateService>();
        services.AddScoped<IShippingCalculationService, ShippingCalculationService>();
        services.AddScoped<IShippingMethodIntegrateCalculation, ShippingMethodIntegrateCalculation>();
        services.AddScoped<IShippingMethodAvailabilityService, ShippingMethodAvailabilityService>();
        services.AddScoped<ISuperFastShippingService, SuperFastShippingService>();
        services.AddScoped<IShippingOptionService, ShippingOptionService>();
        // s15v CC1a: phương án theo cách nhận hàng; module Stores thay NoStorePickupPlanner bằng bản thật
        services.AddScoped<ICheckoutShippingPlanner, CheckoutShippingPlanner>();
        services.AddScoped<IStorePickupPlanner, NoStorePickupPlanner>();
        // s15v F&B: món làm khi gọi; module FoodService thay NoRecipeBook bằng bản thật
        services.AddScoped<IRecipeBook, NoRecipeBook>();
        services.AddScoped<IOrderLineStock, OrderLineStock>();
        services.AddScoped<ISellableStock, SellableStock>();
        services.AddScoped<IStockWriteOffService, StockWriteOffService>();
        // s15v F&B 3b: phiếu kiểm kê (đếm mù, duyệt, ghi sổ) — lõi kho, không cần module lô
        services.AddScoped<IStocktakeService, StocktakeService>();
        // Realtime (design/realtime.md): việc sau commit + gợi ý màn hình cửa hàng (mặc định không đẩy; module Realtime thay)
        services.AddSingleton<AfterCommitInterceptor>();
        services.AddScoped<IAfterCommit, AfterCommit>();
        services.AddScoped<IStoreScreenPush, NoStoreScreenPush>();
        services.AddScoped<IStoreScreens, StoreScreens>();
        // R2: đơn → bàn, mã QR → bàn (module DineIn thay)
        services.AddScoped<IOrderTableLookup, NoOrderTables>();
        services.AddScoped<IGuestTableTokens, NoGuestTables>();
        services.AddScoped<IPosDisplayDevices, NoPosDisplayDevices>();
        // VX8b: nhật ký đơn bất biến (bộ chặn scoped: biết người thao tác) — module Stores thay kiểm quyền cửa hàng
        services.AddScoped<OrderAuditContext>();
        services.AddScoped<OrderAuditInterceptor>();
        services.AddScoped<IOrderAuditService, OrderAuditService>();
        services.AddScoped<IStoreAccessCheck, NoStoreAccessCheck>();
        // 3c: ca bán cho phiếu kiểm kê cuối ca — module POS thay bằng ca thật
        services.AddScoped<IStocktakeShiftScope, NoStocktakeShifts>();
        // s15v F&B 2a: công thức mẻ + phiếu nấu mẻ (bán thành phẩm / thành phẩm)
        services.AddScoped<IStockProductionService, StockProductionService>();
        // s15v F&B 1e-1: đơn vị mua quy đổi (FB4)
        services.AddScoped<IPurchaseUnitService, PurchaseUnitService>();
        // s15v F&B 1e-2: phiếu mua nhanh; chi từ két = điểm mở rộng (module POS thay NoStoreCashDrawer)
        services.AddScoped<IQuickPurchaseService, QuickPurchaseService>();
        services.AddScoped<IStoreCashDrawer, NoStoreCashDrawer>();
        // s15v F&B 1e-3: sổ hoàn ứng + báo cáo vốn nhập hàng + nhắc khoản ứng quá hạn
        services.AddScoped<IExpenseAdvanceService, ExpenseAdvanceService>();
        if (workersEnabled) services.AddHostedService<ExpenseAdvanceReminderWorker>();
        services.AddScoped<IStorePickupLifecycle, NoStorePickupLifecycle>();
        // s15v CC1c: giao đơn nhận tại cửa hàng (module POS gọi)
        services.AddScoped<IStorePickupHandover, StorePickupHandover>();
        // s15v CC1d: hủy đơn nhận tại cửa hàng chưa giao (hết hạn / cửa hàng hủy) + hoàn tiền (module Stores gọi)
        services.AddScoped<IStorePickupCancellation, StorePickupCancellation>();
        services.AddScoped<IWarehouseAllocationService, WarehouseAllocationService>();
        // Trang sản phẩm: từng phiên bản giao được / chỉ nhận tại cửa hàng / hết hàng
        services.AddScoped<IVariantPurchaseAvailability, VariantPurchaseAvailability>();
        services.AddScoped<IWarehouseShippingMethodRepository, WarehouseShippingMethodRepository>();
        services.AddScoped<IShippingSystemConfigRepository, ShippingSystemConfigRepository>();
        services.AddScoped<IShippingMethodService, ShippingMethodService>();
        services.AddScoped<IShippingProviderService, ShippingProviderService>();
        services.AddScoped<IShipmentService, ShipmentService>();
        services.AddScoped<IShipmentTrackingService, ShipmentTrackingService>();
        // Đối soát tracking định kỳ khi webhook bị mất (chỉ đọc ở carrier; Tracking:Reconcile:Enabled, mặc định tắt)
        services.Configure<TrackingReconcileOptions>(configuration.GetSection(TrackingReconcileOptions.SectionName));
        services.AddScoped<ICarrierTrackingSource, GhnTrackingSource>();
        services.AddScoped<ITrackingReconcileService, TrackingReconcileService>();
        if (workersEnabled) services.AddHostedService<TrackingReconcileWorker>();
        // COD: đối soát tiền hãng thu hộ chuyển về (chỉ đọc ở hãng; Payments:Cod:Reconcile)
        services.Configure<CodReconcileOptions>(configuration.GetSection(CodReconcileOptions.SectionName));
        services.AddScoped<ICarrierCodSource, GhnCodSource>();
        services.AddScoped<ICodReconcileService, CodReconcileService>();
        if (workersEnabled) services.AddHostedService<CodReconcileWorker>();
        // Label quá hạn mà hãng chưa lấy hàng → báo kho + Admin (BusinessSettings Shipping.PickupDelayAlertHours, 0 = tắt)
        services.AddScoped<IShipmentPickupDelayService, ShipmentPickupDelayService>();
        if (workersEnabled) services.AddHostedService<ShipmentPickupDelayWorker>();
        // Giao thất bại (design/failed-delivery.md): giao lại / cho hoàn / nhận hàng hoàn / chốt tiền + nhắc việc (DF6)
        services.AddScoped<IFailedDeliveryService, FailedDeliveryService>();
        services.AddScoped<IFailedDeliveryReminderService, FailedDeliveryReminderService>();
        if (workersEnabled) services.AddHostedService<FailedDeliveryReminderWorker>();

        // Fulfillment / packing
        services.AddScoped<IFulfillmentService, FulfillmentService>();
        services.AddScoped<IParcelEstimationService, ParcelEstimationService>();
        services.AddScoped<IParcelSpecificationCalculator, ParcelSpecificationCalculator>();
        services.AddScoped<IParcelSplitter, ParcelSplitter>();
        services.AddScoped<IParcelSystemConfigRepository, ParcelSystemConfigRepository>();
        services.AddScoped<IOrderWarehouseRepository, OrderWarehouseRepository>();
        services.AddScoped<IOrderWarehouseItemRepository, OrderWarehouseItemRepository>();
        services.AddScoped<IOrderWarehouseShipmentRepository, OrderWarehouseShipmentRepository>();
        services.AddScoped<IOrderWarehouseShipmentProviderRepository, OrderWarehouseShipmentProviderRepository>();
        services.AddScoped<IOrderWarehouseShipmentParcelProviderRepository, OrderWarehouseShipmentParcelProviderRepository>();
        services.AddScoped<IPackingRepository, PackingRepository>();
        services.AddScoped<IPackingService, PackingService>();
        // Phạm vi kho của nhân viên kho (role Warehouse + UserWarehouses); Admin = mọi kho
        services.AddScoped<IWarehouseScope, WarehouseScope>();
        services.AddScoped<IWarehouseStaffService, WarehouseStaffService>();
        // Nhiều role / tài khoản (UserRoles ∪ vai trò chính User.RoleID)
        services.AddScoped<IUserRoleService, UserRoleService>();
        services.AddScoped<IShipmentLabelVoidService, ShipmentLabelVoidService>();
        services.AddScoped<IAfterSaleShipmentRouteResolver, AfterSaleShipmentRouteResolver>();

        // After-sales
        services.AddScoped<IAfterSalesRepository, AfterSalesRepository>();
        services.AddScoped<IAfterSaleImageRepository, AfterSaleImageRepository>();
        services.Configure<AfterSalePhotoOptions>(configuration.GetSection(AfterSalePhotoOptions.SectionName));
        services.AddScoped<IAftersaleImageService, AfterSaleImageService>();
        services.AddScoped<IAfterSalesService, AfterSalesService>();
        services.AddScoped<IInPersonReturnService, InPersonReturnService>();
        services.AddScoped<IInPersonOnlineReturnService, InPersonOnlineReturnService>();
        services.AddScoped<IAfterSaleLogisticsService, AfterSaleLogisticsService>();
        // R3: cách gửi trả (lõi: hãng vận chuyển; module cửa hàng thêm InStore)
        services.AddScoped<IAfterSaleReturnMethod, CarrierReturnMethod>();
        services.AddScoped<IAfterSaleReturnMethod, SelfShipReturnMethod>();
        services.AddScoped<IAfterSaleReturnMethods, AfterSaleReturnMethods>();
        // 2026-11-01: trả hàng do khách — chặn mua nhãn trả khi phí thật vượt phần trừ được (khách trả phần chênh trước)
        services.AddScoped<IAfterSaleLabelPurchaseGuard, CustomerPaidReturnLabelGuard>();
        services.AddScoped<IAfterSalePaymentPreparer, ExchangeChargePaymentPreparer>();
        services.AddScoped<AfterSaleChargeObligations>();
        services.AddScoped<IAfterSalePaymentPolicy>(sp => sp.GetRequiredService<AfterSaleChargeObligations>());

        // Reviews / social
        services.AddScoped<ICommentRepository, CommentRepository>();
        services.AddScoped<ICommentLikeRepository, CommentLikeRepository>();
        services.AddScoped<ICommentImageRepository, CommentImageRepository>();
        services.AddScoped<ICommentImageService, CommentImageService>();
        services.AddScoped<ICommentService, CommentService>();
        services.AddScoped<IRatingRepository, RatingRepository>();
        services.AddScoped<IRatingService, RatingService>();
        services.AddScoped<IWishlistRepository, WishlistRepository>();
        services.AddScoped<IWishlistService, WishlistService>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<IReportReasonTemplateRepository, ReportReasonTemplateRepository>();
        services.AddScoped<IReportReasonTemplateService, ReportReasonTemplateService>();
        services.AddScoped<IReasonTemplateService, ReasonTemplateService>();
        services.AddScoped<IUserReportRepository, UserReportRepository>();
        services.AddScoped<IReportService, ReportService>();
        services.AddReportTargetHandlers();
        // Module tùy chọn (POS, design/pos.md)
        services.AddStoresModule(workersEnabled);
        services.AddPosModule(workersEnabled);
        services.AddFoodServiceModule(workersEnabled);
        // F&B 3a: lô + hạn sử dụng (thay NoStockLots; chỉ tác động khi bật Inventory.LotTrackingEnabled)
        services.AddStockLotsModule(workersEnabled);
        // s15v F&B 2b: phiếu bếp / màn hình bếp (sau POS: thay nguồn trạng thái món)
        services.AddKitchenModule();
        // s15v DineIn: phục vụ tại bàn (cần POS)
        services.AddDineInModule(workersEnabled);
        // Realtime: gợi ý màn hình cửa hàng (thay NoStoreScreenPush; cần Stores cho kiểm quyền vào nhóm)
        services.AddRealtimeModule();
        services.AddChatModule(workersEnabled);
        services.AddScoped<IUserNotificationRepository, UserNotificationRepository>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IPurchaseVerifier, PurchaseVerifier>();
        // Sự kiện nghiệp vụ (outbox + dispatcher, handler tự đăng ký) và thông báo in-app + realtime
        // Dispatcher bật/tắt riêng được (vd. chạy kiểm thử song song app khác mà không nhân đôi worker gọi provider)
        services.AddDomainEvents(configuration.GetValue("DomainEvents:WorkerEnabled", workersEnabled));
        // Realtime cùng hợp đồng ngày giờ với API (UTC kèm "Z")
        // HubCallerFilter: kiểm quyền trong hub (StoreHub, KitchenHub) theo đúng người gọi
        services.AddSignalR(o => Microsoft.AspNetCore.SignalR.HubOptionsExtensions.AddFilter<HubCallerFilter>(o)).AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter()));
        services.AddScoped<INotificationPublisher, NotificationPublisher>();
        services.AddScoped<INotificationRecipients, NotificationRecipients>();
        services.AddScoped<INotificationPushChannel, SignalRNotificationChannel>();

        // User rank
        services.AddScoped<IRankRepository, RankRepository>();
        services.AddScoped<IUserRankRepository, UserRankRepository>();
        services.AddScoped<IRankService, RankService>();


        // Unit of Work
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }
}
