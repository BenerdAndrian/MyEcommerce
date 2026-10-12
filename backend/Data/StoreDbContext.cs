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
        public DbSet<OrderAllocation> OrderAllocations { set; get; }

        public DbSet<PaymentTransaction> PaymentTransaction { set; get; }
        public DbSet<Shipment> Shipment { set; get; }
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

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            base.OnConfiguring(optionsBuilder);
        }

        //FluentAPI
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            SeedData.Seed(modelBuilder);
            // tạo chỉ mục để select query nhanh hơn và set unique để tránh race condition
            modelBuilder.Entity<User>().HasIndex(u => u.Email)
                                       .IsUnique();
            modelBuilder.Entity<User>().HasIndex(u => u.UserName)
                                       .IsUnique();

            modelBuilder.Entity<Province>()
             .HasKey(x => x.ProvinceId);

            modelBuilder.Entity<Ward>()
                .HasKey(x => x.WardId);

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

            modelBuilder.Entity<OrderAllocation>()
                        .HasOne(x => x.OrderItem)
                        .WithMany()
                        .HasForeignKey(x => x.OrderItemId)
                        .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<OrderAllocation>()
                        .HasOne(x => x.Warehouse)
                        .WithMany()
                        .HasForeignKey(x => x.WarehouseId)
                        .OnDelete(DeleteBehavior.NoAction);

        }
    }
}