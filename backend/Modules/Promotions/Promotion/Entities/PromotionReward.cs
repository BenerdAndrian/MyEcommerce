using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("PromotionRewards")]
    public class PromotionReward : Entity
    {
       
        public int PromotionId{set;get;}
        public virtual Promotion Promotion{set;get;}=null!;
        public PromotionRewardTypes PromotionRewardTypes{set;get;}
        public RewardApplicationScope? RewardApplicationScope{set;get;}
        public decimal? Value{set;get;}
        public decimal? MaxDiscountAmount{set;get;}
        //id product tặng kèm
        public int? ProductId{set;get;}
        // Variant quà tặng (hàng tồn kho thật được giữ/xuất kho như item thường)
        public int? ProductVariantId{set;get;}
        public Product? Product{set;get;}
        public int? Quantity{set;get;}
        // Quà: phiên bản nào (GiftMode) + lặp theo bội số điều kiện (mua 5 tặng 1 → mua 10 tặng 2). Mặc định = như cũ.
        public GiftMode GiftMode{set;get;}
        public bool GiftRepeatPerMultiple{set;get;}

    }
}