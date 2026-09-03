using ef;
using es;

public class UpdatePromotionRewardDto
{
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
