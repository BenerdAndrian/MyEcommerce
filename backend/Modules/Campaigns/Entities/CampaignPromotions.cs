using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("CampaignPromotions")]
    public class CampaignPromotion : Entity
    {
      
        public int CampaignId { set; get; }
        public virtual Campaign Campaign{set;get;} = null!;
        public int PromotionId{set;get;}
        public Promotion Promotion{set;get;} = null!;

    }
}