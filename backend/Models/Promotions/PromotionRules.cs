using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("PromotionRules")]
    public class PromotionRule
    {
        [Key]
        public int PromotionRuleId { set; get; }
        public int PromotionId{set;get;}
        public virtual Promotion Promotion{set;get;}=null!;
        public PromotionRuleType PromotionRuleType{set;get;}
        public PromotionOperator PromotionOperator{set;get;}
        public PromotionScopes PromotionScope{set;get;}
        public decimal Value{set;get;} 
        public int? ProductId{set;get;}
        public virtual Product Product{set;get;}=null!;
        public int? CategoryId{set;get;}
        public virtual Category Category{set;get;}=null!;

    }
}