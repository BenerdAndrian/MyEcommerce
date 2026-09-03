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
        public string Value{set;get;} =null!;
       

    }
}