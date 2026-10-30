using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class PartnerConfiguration : IEntityTypeConfiguration<Partner>
{
    public void Configure(EntityTypeBuilder<Partner> builder)
    {
        builder.ToTable("Partners");
        builder.HasIndex(x => x.Code).IsUnique();
    }
}

public class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("PurchaseOrders");
        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => new { x.WarehouseId, x.Status });
        builder.HasOne(x => x.Partner).WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);

        foreach (var money in new[] { nameof(PurchaseOrder.SubTotal), nameof(PurchaseOrder.DiscountTotal), nameof(PurchaseOrder.TaxTotal),
                     nameof(PurchaseOrder.OtherCosts), nameof(PurchaseOrder.GrandTotal) })
            builder.Property(money).HasPrecision(18, 2);
    }
}

public class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("PurchaseOrderLines");
        builder.HasOne(x => x.PurchaseOrder).WithMany(x => x.Lines).HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.ProductVariant).WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.ProductVariantId);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.PurchaseUnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        builder.Property(x => x.LineTotal).HasPrecision(18, 2);
        builder.Property(x => x.TaxRate).HasPrecision(5, 2);
    }
}

public class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> builder)
    {
        builder.ToTable("GoodsReceipts");
        builder.HasOne(x => x.PurchaseOrder).WithMany(x => x.Receipts).HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.PurchaseOrderId, x.Number }).IsUnique();
        // ⚙️ Idempotency: một khóa chỉ tạo được 1 phiếu trong PO (lần gửi lại đụng index → trả phiếu cũ)
        builder.HasIndex(x => new { x.PurchaseOrderId, x.IdempotencyKey }).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
    }
}

public class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> builder)
    {
        builder.ToTable("GoodsReceiptLines");
        builder.HasOne(x => x.GoodsReceipt).WithMany(x => x.Lines).HasForeignKey(x => x.GoodsReceiptId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.PurchaseOrderLine).WithMany().HasForeignKey(x => x.PurchaseOrderLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.ExcessStatus });
    }
}

public class PartnerPaymentConfiguration : IEntityTypeConfiguration<PartnerPayment>
{
    public void Configure(EntityTypeBuilder<PartnerPayment> builder)
    {
        builder.ToTable("PartnerPayments");
        builder.HasOne(x => x.PurchaseOrder).WithMany(x => x.Payments).HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.PurchaseOrderId, x.PaidAt });
    }
}


public class PurchaseDocumentConfiguration : IEntityTypeConfiguration<PurchaseDocument>
{
    public void Configure(EntityTypeBuilder<PurchaseDocument> builder)
    {
        builder.ToTable("PurchaseDocuments");
        builder.HasOne(x => x.Partner).WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.PurchaseOrder).WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.AmountBeforeTax).HasPrecision(18, 2);
        builder.Property(x => x.TaxAmount).HasPrecision(18, 2);
        builder.HasIndex(x => x.PurchaseOrderId);
        // ⚙️ Một hóa đơn / chứng từ của đối tác chỉ ghi nhận 1 lần (bấm 2 lần, 2 người cùng nhập); chứng từ đã hủy không tính
        builder.HasIndex(x => new { x.PartnerId, x.Kind, x.Series, x.Number }).IsUnique()
            .HasFilter("[Number] IS NOT NULL AND [VoidedAt] IS NULL");
    }
}

public class PurchaseOrderDispatchConfiguration : IEntityTypeConfiguration<PurchaseOrderDispatch>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderDispatch> builder)
    {
        builder.ToTable("PurchaseOrderDispatches");
        builder.HasOne(x => x.PurchaseOrder).WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.PurchaseOrderId, x.CreatedAt });
        // ⚙️ Claim-before-send: khóa trùng → đụng index → trả lần gửi đã có, không gửi email thứ 2
        builder.HasIndex(x => new { x.PurchaseOrderId, x.IdempotencyKey }).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
    }
}
