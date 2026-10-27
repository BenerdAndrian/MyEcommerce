using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ef
{
    public class StoreDbContext : DbContext
    {
        public StoreDbContext(DbContextOptions<StoreDbContext> options) : base(options) { }
        //Ilogger
        public static ILoggerFactory loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.AddFilter(DbLoggerCategory.Query.Name, LogLevel.Information);
            builder.AddFilter(DbLoggerCategory.Database.Name, LogLevel.Information);
            builder.AddConsole();
        });

        public DbSet<Cart> Carts { set; get; }
        public DbSet<CartItem> CartItems { set; get; }
        public DbSet<Category> Categories { set; get; }
        // public DbSet<CategoryItem> CategoryItems{set;get;}
        public DbSet<Comment> Comments { set; get; }
        public DbSet<Order> Orders { set; get; }
        public DbSet<OrderItem> OrderItems { set; get; }

        public DbSet<Product> Products { set; get; }
        public DbSet<ProductImage> ProductImages { set; get; }
        public DbSet<Rating> Ratings { set; get; }
        public DbSet<Role> Roles { set; get; }
        public DbSet<Stock> Stocks { set; get; }
        public DbSet<Warehouse> Warehouses { set; get; }
        public DbSet<User> Users { set; get; }
        public DbSet<Province> Provinces => Set<Province>();
        public DbSet<Ward> Wards => Set<Ward>();

        public DbSet<Countries> Countries => Set<Countries>();
        public DbSet<UserAddress> UserAddresses { set; get; }
        public DbSet<ProductOptions> ProductOptions { set; get; }
        public DbSet<OptionValue> OptionValues { set; get; }
        public DbSet<ProductVariants> ProductVariants { set; get; }
        public DbSet<ProductVariantValue> ProductVariantValue { set; get; }
        public DbSet<UserFavoriteProduct> UserFavoriteProducts { set; get; }

        public DbSet<InventoryTransaction> InventoryTransactions { set; get; }
        public DbSet<Payment> Payments { set; get; }
        public DbSet<PaymentMethods> PaymentMethods { set; get; }
        public DbSet<PaymentTransaction> PaymentTransaction { set; get; }
        public DbSet<PaymentRefund> PaymentRefunds { set; get; }
        public DbSet<ShipmentProvider> ShipmentProvider { set; get; }
        public DbSet<ShipmentTrackingEvent> ShipmentTrackingEvent { set; get; }
        public DbSet<ShippingMethod> ShippingMethod { set; get; }
        public DbSet<CancellationRequest> CancellcationRequest { set; get; }
        public DbSet<OrderPromotionReward> OrderPromotionRewards { set; get; }
        public DbSet<OrderPromotion> OrderPromotions { set; get; }
        public DbSet<CampaignImage> CampaignImages { set; get; }
        public DbSet<CampaignPromotion> CampaignPromotions { set; get; }
        public DbSet<Campaign> Campaigns { set; get; }
        public DbSet<PromotionCoupon> PromotionCoupon { set; get; }
        public DbSet<PromotionReward> PromotionReward { set; get; }
        public DbSet<PromotionRule> PromotionRule { set; get; }
        public DbSet<Promotion> Promotion { set; get; }
        public DbSet<PromotionVoucher> PromotionVoucher { set; get; }
        public DbSet<UserVoucher> UserVoucher { set; get; }
        public DbSet<CommentImage> CommentImage { set; get; }
        public DbSet<CommentLike> CommentLike { set; get; }
        public DbSet<ProductTag> ProductTag { set; get; }
        public DbSet<Tag> Tag { set; get; }
        public DbSet<UserRating> UserRating { set; get; }
        public DbSet<WishList> WishList { set; get; }
        public DbSet<Rank> Rank { set; get; }
        public DbSet<UserRank> UserRank { set; get; }

        // Phase B (2026-10-13): entity đã có repository nhưng trước đây không nằm trong model EF
        // (không DbSet, không navigation tới) -> Set<T>() ném lỗi lúc chạy. Cần migration (chờ duyệt).
        public DbSet<AfterSaleImages> AfterSaleImages { set; get; }
        public DbSet<ImageDeletionJob> ImageDeletionJobs { set; get; }
        public DbSet<Notification> Notifications { set; get; }
        public DbSet<UserNotification> UserNotifications { set; get; }
        public DbSet<ParcelSystemConfig> ParcelSystemConfigs { set; get; }
        public DbSet<ShippingSystemConfig> ShippingSystemConfigs { set; get; }
        public DbSet<ProductVariantSpecification> ProductVariantSpecifications { set; get; }
        public DbSet<Report> Reports { set; get; }
        public DbSet<ReportReasonTemplate> ReportReasonTemplates { set; get; }
        public DbSet<ReportTarget> ReportTargets { set; get; }
        public DbSet<UserReport> UserReports { set; get; }
        public DbSet<WarehouseShippingMethod> WarehouseShippingMethods { set; get; }
        public DbSet<ExchangeRate> ExchangeRates { set; get; }
        public DbSet<PromotionUsageReservation> PromotionUsageReservations { set; get; }
        public DbSet<PromotionUsageReservationItem> PromotionUsageReservationItems { set; get; }
        public DbSet<PromotionUsageEvent> PromotionUsageEvents { set; get; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            base.OnConfiguring(optionsBuilder);
        }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            base.ConfigureConventions(configurationBuilder);

            // SQL Server: tránh multiple cascade paths (xem NoConventionalCascadeConvention)
            configurationBuilder.Conventions.Add(_ => new NoConventionalCascadeConvention());
        }

        //FluentAPI
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Các IEntityTypeConfiguration (Brand, Attribute, ProductAttribute,
            // ProductVariantSpecification, PackagingSpec, Parcel) trước đây không được áp dụng
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(StoreDbContext).Assembly);

            // Countries trước: seed Warehouse/UserAddress/Order tham chiếu CountryId (Vietnam = 243)
            CountrySeedData.Seed(modelBuilder);
            SeedData.Seed(modelBuilder);

            modelBuilder.Entity<Countries>(country =>
            {
                country.Property(x => x.CountryName).HasMaxLength(100);
                country.Property(x => x.CountryCode).HasMaxLength(2);
                country.HasIndex(x => x.CountryCode).IsUnique();
            });
            // tạo chỉ mục để select query nhanh hơn và set unique để tránh race condition
            // Email / SĐT duy nhất khi có (tài khoản tạo tại quầy không có email; tài khoản online chưa có SĐT)
            modelBuilder.Entity<User>().HasIndex(u => u.Email)
                                       .IsUnique()
                                       .HasFilter("[Email] IS NOT NULL");
            modelBuilder.Entity<User>().HasIndex(u => u.PhoneNumber)
                                       .IsUnique()
                                       .HasFilter("[PhoneNumber] IS NOT NULL");
            modelBuilder.Entity<User>().HasIndex(u => u.UserName)
                                       .IsUnique();
            // s15u: worker xóa tài khoản tìm yêu cầu đến hạn
            modelBuilder.Entity<User>().HasIndex(u => u.DeletionScheduledAt)
                                       .HasFilter("[DeletionScheduledAt] IS NOT NULL");

            modelBuilder.Entity<Province>()
                .HasMany(x => x.Wards)
                .WithOne(x => x.Province)
                .HasForeignKey(x => x.ProvinceId)
                .OnDelete(DeleteBehavior.Restrict);

            // Product -> ProductVariant
            modelBuilder.Entity<ProductVariants>()
                .HasOne(x => x.Product)
                .WithMany(x => x.ProductVariants)
                .HasForeignKey(x => x.ProductID)
                .OnDelete(DeleteBehavior.Cascade);

            // ProductVariant -> ProductImage
            modelBuilder.Entity<ProductImage>()
                .HasOne(x => x.ProductVariants)
                .WithMany(x => x.ProductImages)
                .HasForeignKey(x => x.ProductVariantID)
                .OnDelete(DeleteBehavior.Cascade);

            // Product -> ProductImage
            modelBuilder.Entity<ProductImage>()
                .HasOne(x => x.Product)
                .WithMany(x => x.ProductImages)
                .HasForeignKey(x => x.ProductID)
                .OnDelete(DeleteBehavior.NoAction);

            //optionValue->productVariantValue
            modelBuilder.Entity<ProductVariantValue>()
                         .HasOne(x => x.OptionValue)
                         .WithMany(x => x.ProductVariantValues)
                         .HasForeignKey(x => x.OptionValueID)
                         .OnDelete(DeleteBehavior.NoAction);

        }
    }
}