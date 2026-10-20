using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class CommentConfiguration : IEntityTypeConfiguration<Comment>
{
    public void Configure(EntityTypeBuilder<Comment> builder)
    {
        // Tự tham chiếu: DB NO ACTION (xóa bình luận gốc thì service xóa các trả lời trước, cùng transaction)
        builder.HasOne(x => x.ParentComment)
            .WithMany(x => x.Replies)
            .HasForeignKey(x => x.ParentCommentId)
            .OnDelete(DeleteBehavior.NoAction);

        // Danh sách bình luận gốc theo sản phẩm + trả lời theo bình luận gốc
        builder.HasIndex(x => new { x.ProductId, x.ParentCommentId });
    }
}

public class CommentLikeConfiguration : IEntityTypeConfiguration<CommentLike>
{
    public void Configure(EntityTypeBuilder<CommentLike> builder)
    {
        // Một user thích một bình luận đúng 1 lần, kể cả 2 request cùng lúc (trước chỉ kiểm tra rồi thêm)
        builder.HasIndex(x => new { x.CommentId, x.UserId }).IsUnique();
    }
}
