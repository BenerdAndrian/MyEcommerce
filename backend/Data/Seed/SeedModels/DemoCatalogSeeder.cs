using System.Text.Json;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

// Catalogue for the public demo (Development only, "DevSeed:DemoCatalog:Enabled" = true; data in Data/Seed/demo-catalog.json).
//  - Products: category (created by name when missing) + product + variant + stock + packed-unit spec + photos.
//    A SKU that already exists is skipped entirely, so running it again changes nothing.
//  - Photos: CC0 / public-domain images, uploaded to the shop's Cloudinary by URL (square crop), stored as ProductImage.
//  - ExistingProducts: replace the placeholder images (placehold.co) of the seeded demo products, only while they have no real photo.
//  - HideSkuPrefixes: hide internal test products (e.g. the "DEV-" packing cases) from the storefront.
public static class DemoCatalogSeeder
{
    public const string EnabledKey = "DevSeed:DemoCatalog:Enabled";
    private const string PlaceholderHost = "https://placehold.co/";

    public static async Task<DemoCatalogReport> SeedAsync(IServiceProvider services, string dataFile, ILogger logger, CancellationToken cancellationToken = default)
    {
        var report = new DemoCatalogReport();
        var data = JsonSerializer.Deserialize<DemoCatalogData>(await File.ReadAllTextAsync(dataFile, cancellationToken))
            ?? throw new InvalidOperationException($"DemoCatalog: cannot read {dataFile}.");

        var db = services.GetRequiredService<StoreDbContext>();
        var packagingSpecs = services.GetRequiredService<IPackagingSpecService>();
        var cloudinary = CreateCloudinary(services.GetRequiredService<IOptions<CloudinarySettings>>().Value);
        var baseDir = Path.GetDirectoryName(Path.GetFullPath(dataFile))!;

        foreach (var item in data.Products)
        {
            var existingProductId = await db.Set<ProductVariants>().Where(x => x.SKU == item.Sku).Select(x => (int?)x.ProductID).FirstOrDefaultAsync(cancellationToken);
            if (existingProductId != null)
            {
                // Product already seeded: only retry the photos when an earlier run could not upload any
                if (!await db.Set<ProductImage>().AnyAsync(x => x.ProductID == existingProductId, cancellationToken))
                    report.Images += await AddImagesAsync(db, cloudinary, data.CloudinaryFolder, baseDir, existingProductId.Value, item.Sku, item.Images, logger, cancellationToken);
                continue;
            }

            var category = await FindOrCreateCategoryAsync(db, item.Category, report, cancellationToken);
            var product = new Product
            {
                ProductName = item.ProductName,
                Description = item.Description,
                CategoryID = category.Id,
                IsActive = true
            };
            var variant = new ProductVariants { Product = product, SKU = item.Sku, Price = item.Price, IsActive = true };
            db.Add(product);
            db.Add(variant);
            foreach (var stock in item.Stocks)
                db.Add(new Stock { ProductVariants = variant, WarehouseID = stock.WarehouseId, OnHand = stock.OnHand, ReservedQuantity = 0 });
            await db.SaveChangesAsync(cancellationToken);

            await packagingSpecs.CreateProductVariantPackagingSpec(variant.Id, new CreatePackagingSpecDto
            {
                Weight = item.PackagingSpec.Weight,
                Length = item.PackagingSpec.Length,
                Width = item.PackagingSpec.Width,
                Height = item.PackagingSpec.Height,
                Description = "Demo catalogue (packed unit)"
            });

            report.Images += await AddImagesAsync(db, cloudinary, data.CloudinaryFolder, baseDir, product.Id, item.Sku, item.Images, logger, cancellationToken);
            report.Products++;
            logger.LogInformation("DemoCatalog: {Sku} {Name} added.", item.Sku, item.ProductName);
        }

        foreach (var existing in data.ExistingProducts)
        {
            var images = await db.Set<ProductImage>().Where(x => x.ProductID == existing.ProductId).ToListAsync(cancellationToken);
            if (images.Any(x => !x.ImageUrl.StartsWith(PlaceholderHost, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (!await db.Set<Product>().AnyAsync(x => x.Id == existing.ProductId, cancellationToken))
                continue;

            db.RemoveRange(images);
            await db.SaveChangesAsync(cancellationToken);
            report.Images += await AddImagesAsync(db, cloudinary, data.CloudinaryFolder, baseDir, existing.ProductId, $"product-{existing.ProductId}", existing.Images, logger, cancellationToken);
            report.ExistingProductsUpdated++;
        }

        foreach (var prefix in data.HideSkuPrefixes.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            report.Hidden += await db.Set<Product>()
                .Where(p => p.IsActive && p.ProductVariants.Any(v => v.SKU.StartsWith(prefix)))
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, false), cancellationToken);
        }

        return report;
    }

    private static async Task<Category> FindOrCreateCategoryAsync(StoreDbContext db, string name, DemoCatalogReport report, CancellationToken cancellationToken)
    {
        var category = await db.Set<Category>().FirstOrDefaultAsync(x => x.CategoryName == name, cancellationToken);
        if (category != null)
            return category;

        category = new Category { CategoryName = name, CreatedAt = DateTime.UtcNow };
        db.Add(category);
        await db.SaveChangesAsync(cancellationToken);
        report.Categories++;
        return category;
    }

    // Upload each photo (by URL, Cloudinary fetches it; or from a file next to the data file), square 1000 px;
    // the first photo is the primary one
    private static async Task<int> AddImagesAsync(
        StoreDbContext db, Cloudinary cloudinary, string folder, string baseDir, int productId, string key,
        List<DemoCatalogImage> images, ILogger logger, CancellationToken cancellationToken)
    {
        var added = 0;
        for (var i = 0; i < images.Count; i++)
        {
            var source = string.IsNullOrWhiteSpace(images[i].File) ? images[i].Url : Path.Combine(baseDir, images[i].File!);
            var uploaded = await UploadAsync(cloudinary, folder, $"{key.ToLowerInvariant()}-{i + 1}", source);
            if (uploaded == null)
            {
                logger.LogWarning("DemoCatalog: could not upload image {Index} of {Key} ({Source}).", i + 1, key, source);
                continue;
            }

            db.Add(new ProductImage
            {
                ProductID = productId,
                ImageUrl = uploaded.SecureUrl.ToString(),
                PublicId = uploaded.PublicId,
                IsPrimary = added == 0,
                DisplayOrder = added
            });
            added++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return added;
    }

    // FileDescription takes a URL or a local path
    private static async Task<ImageUploadResult?> UploadAsync(Cloudinary cloudinary, string folder, string publicId, string source)
    {
        foreach (var gravity in new[] { "auto", "center" })
        {
            var result = await cloudinary.UploadAsync(new ImageUploadParams
            {
                File = new FileDescription(source),
                Folder = folder,
                PublicId = publicId,
                Overwrite = true,
                Transformation = new Transformation().Width(1000).Height(1000).Crop("fill").Gravity(gravity).Quality("auto")
            });
            if (result.Error == null && result.SecureUrl != null)
                return result;
        }
        return null;
    }

    private static Cloudinary CreateCloudinary(CloudinarySettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.CloudName) || string.IsNullOrWhiteSpace(settings.ApiKey) || string.IsNullOrWhiteSpace(settings.ApiSecret))
            throw new InvalidOperationException("DemoCatalog: CloudinarySettings (CloudName, ApiKey, ApiSecret) are required to upload the photos.");

        var cloudinary = new Cloudinary(new Account(settings.CloudName, settings.ApiKey, settings.ApiSecret));
        cloudinary.Api.Secure = true;
        return cloudinary;
    }
}

public class DemoCatalogReport
{
    public int Categories { get; set; }
    public int Products { get; set; }
    public int Images { get; set; }
    public int ExistingProductsUpdated { get; set; }
    public int Hidden { get; set; }

    public override string ToString() =>
        $"{Categories} categories, {Products} products, {Images} images, {ExistingProductsUpdated} existing products with photos, {Hidden} test products hidden";
}

public class DemoCatalogData
{
    public string CloudinaryFolder { get; set; } = "demo-catalog";
    public List<string> HideSkuPrefixes { get; set; } = [];
    public List<DemoCatalogProduct> Products { get; set; } = [];
    public List<DemoCatalogExistingProduct> ExistingProducts { get; set; } = [];
}

public class DemoCatalogProduct
{
    public string Sku { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Description { get; set; } = string.Empty;
    public DevSeedPackagingSpec PackagingSpec { get; set; } = new();
    public List<DevSeedStock> Stocks { get; set; } = [];
    public List<DemoCatalogImage> Images { get; set; } = [];
}

public class DemoCatalogExistingProduct
{
    public int ProductId { get; set; }
    public List<DemoCatalogImage> Images { get; set; } = [];
}

public class DemoCatalogImage
{
    // Remote image (Cloudinary fetches it) ...
    public string Url { get; set; } = string.Empty;
    // ... or a file next to the data file (used when the source site blocks automated fetches)
    public string? File { get; set; }
    public string? Source { get; set; }
    public string? License { get; set; }
}
