using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("PromotionTargets")]
    //một promotionTarget chỉ đc có 1 loại target
public class PromotionTarget : Entity
{

    public int PromotionId { get; set; }

    public Promotion Promotion { get; set; } = null!;

    public PromotionTargetType TargetType { get; set; }

    public int? ProductId { get; set; }

    public virtual Product? Product { get; set; }

    public int? ProductVariantId { get; set; }

    public virtual ProductVariants? ProductVariant { get; set; }

    public int? CategoryId { get; set; }

    public virtual Category? Category { get; set; }

    public int? TagId { get; set; }

    public virtual Tag? Tag { get; set; }
}
}