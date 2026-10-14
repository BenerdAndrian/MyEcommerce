using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

// EF mặc định mọi quan hệ bắt buộc là ON DELETE CASCADE; với ~80 bảng SQL Server từ chối
// schema vì "multiple cascade paths" (lỗi 1785, đã chạy thử trên DB nháp). Convention này đổi
// các cascade do convention sinh ra thành ClientCascade: EF vẫn xóa dependent đã load, còn
// constraint trong DB là NO ACTION. Cascade cấu hình tường minh (OnDelete(Cascade)) giữ nguyên.
public class NoConventionalCascadeConvention : IModelFinalizingConvention
{
    public void ProcessModelFinalizing(
        IConventionModelBuilder modelBuilder,
        IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            foreach (var foreignKey in entityType.GetDeclaredForeignKeys())
            {
                // Owned type (snapshot địa chỉ after-sale) luôn đi cùng chủ: giữ cascade
                if (foreignKey.IsOwnership)
                    continue;

                if (foreignKey.DeleteBehavior == DeleteBehavior.Cascade)
                {
                    // fromDataAnnotation: false = nguồn Convention, không ghi đè cấu hình tường minh
                    foreignKey.Builder.OnDelete(DeleteBehavior.ClientCascade, fromDataAnnotation: false);
                }
            }
        }
    }
}
