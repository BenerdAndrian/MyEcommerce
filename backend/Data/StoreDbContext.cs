using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ef
{
    public class StoreDbContext : DbContext
    {
        //Ilogger
        public static ILoggerFactory loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.AddFilter(DbLoggerCategory.Query.Name, LogLevel.Information);
            builder.AddFilter(DbLoggerCategory.Database.Name, LogLevel.Information);
            builder.AddConsole();
        });

        public DbSet<Cart> Carts{set;get;}
        public DbSet<CartItem> CartItems{set;get;}
        public DbSet<Category> Categories{set;get;}
        // public DbSet<CategoryItem> CategoryItems{set;get;}
        public DbSet<Comment> Comments{set;get;}
        public DbSet<Order> Orders{set;get;}
        public DbSet<OrderItem> OrderItems{set;get;}

        public DbSet<Product> Products{set;get;}
        public DbSet<ProductImage> ProductImages{set;get;}
        public DbSet<Rating> Ratings{set;get;}
        public DbSet<Role> Roles{set;get;}
        public DbSet<Stock> Stocks{set;get;}
        public DbSet<User> Users{set;get;}
        public DbSet<ProductOptions> ProductOptions{set;get;}
        public DbSet<OptionValue> OptionValues{set;get;}
        public DbSet<ProductVariants> ProductVariants{set;get;}
        public DbSet<ProductVariantValue> ProductVariantValue{set;get;}
        public DbSet<UserFavoriteProduct> UserFavoriteProducts {set;get;}

        private const string connectionString = @"Data Source = localhost,1433; 
        Initial Catalog=Store; 
        User ID=SA;
        Password=***REMOVED***;
        TrustServerCertificate=True";

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            base.OnConfiguring(optionsBuilder);
            optionsBuilder.UseLoggerFactory(loggerFactory);
            optionsBuilder.UseSqlServer();
            optionsBuilder.UseLazyLoadingProxies();
        }
        
        //FluentAPI
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            // tạo chỉ mục để select query nhanh hơn và set unique để tránh race condition
            modelBuilder.Entity<User>().HasIndex(u=>u.Email)
                                       .IsUnique();
            modelBuilder.Entity<User>().HasIndex(u=>u.UserName)
                                       .IsUnique();
        }
    }
}