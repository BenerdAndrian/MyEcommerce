using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Programs")]
    public class Program
    {
        [Key]
        public int ProgramId { set; get; }

        public string Title { set; get; } = null!;
        public string Description { set; get; } = null!;
        public string? Content { set; get; } = null!;
        public bool? IsActive { set; get; }
        public DateTime? StartedAt { set; get; }
        public DateTime? EndedAt { set; get; }

        public ICollection<ProgramPromotion> ProgramPromotions { get; set; }
    = new List<ProgramPromotion>();
    }
}