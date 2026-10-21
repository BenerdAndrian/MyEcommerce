using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Snapshot dòng hàng lúc đặt (s15e): đổi tên sản phẩm / SKU / giá trị option sau khi đặt không làm đổi đơn cũ.
public class OrderItemSnapshotTests
{
    [Fact]
    public async Task Order_lines_keep_name_sku_and_options_from_placement()
    {
        var (app, orderId, _) = await LabelPurchaseIdempotencyTests.ReadyForPackingAsync();
        await using var _d = app;

        es.OrderItem line;
        await using (var db = app.CreateDbContext())
            line = await db.OrderItems.AsNoTracking().FirstAsync(x => x.OrderID == orderId && !x.IsGift);
        Assert.NotNull(line.ProductNameSnapshot);
        Assert.NotNull(line.SkuSnapshot);
        Assert.NotNull(line.OptionsSnapshotJson);

        string oldName, oldSku;
        List<string> oldValues;
        await using (var db = app.CreateDbContext())
        {
            var variant = await db.Set<ProductVariants>().Include(x => x.Product)
                .Include(x => x.ProductVariantValues).ThenInclude(x => x.OptionValue)
                .SingleAsync(x => x.Id == line.ProductVariantID);
            (oldName, oldSku) = (variant.Product.ProductName, variant.SKU);
            oldValues = variant.ProductVariantValues.Select(x => x.OptionValue.Value).OrderBy(x => x).ToList();

            variant.Product.ProductName = "Tên mới sau khi đặt";
            variant.SKU = "SKU-MOI-" + variant.Id;
            foreach (var value in variant.ProductVariantValues)
                value.OptionValue.Value = "Đổi tên " + value.OptionValueID;
            await db.SaveChangesAsync();
        }

        app.ActAs(3, "Customer");
        var detail = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().GetMyOrderDetailAsync(orderId));
        var item = detail.OrderItems.Single(x => x.OrderItemID == line.Id);
        Assert.Equal((oldName, oldSku), (item.ProductName, item.SKU));
        Assert.Equal(oldValues, item.OptionValues.Select(x => x.Value).OrderBy(x => x).ToList());
    }
}
