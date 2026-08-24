using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("ProgramPromotions")]
    public class ProgramPromotion
    {
        [Key]
        public int ProgramPromotionId { set; get; }
        public int ProgramId { set; get; }
        public virtual Program Program{set;get;} = null!;
        public int PromotionId{set;get;}
        public Promotion Promotion{set;get;} = null!;

    }
}