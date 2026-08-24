using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("ProgramImages")]
    public class ProgramImage
    {
        [Key]
        public int ProgramImageId { set; get; }
        public int ProgramId { set; get; }
        public virtual Program Program{set;get;} = null!;
        public string ImageUrl{set;get;} = null!;
    }
}