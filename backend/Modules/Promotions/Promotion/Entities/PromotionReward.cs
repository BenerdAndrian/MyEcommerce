using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("PromotionRewards")]
    public class PromotionReward
    {
        [Key]
        public int PromotionRewardId { set; get; }
        public int PromotionId{set;get;}
        public virtual Promotion Promotion{set;get;}=null!;
        public PromotionRewardTypes PromotionRewardTypes{set;get;}
        public decimal? Value{set;get;}
        public int? MaxDiscountAmount{set;get;}
        //id product tặng kèm
        public int? ProductId{set;get;}
        public Product? Product{set;get;}
        public int? CategoryId{set;get;}
        public Category? Category{set;get;}
        public int? ProductQuantity{set;get;}

    }
}