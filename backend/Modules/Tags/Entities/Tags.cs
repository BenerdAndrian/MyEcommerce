using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Tags")]
    public class Tag
    {
        [Key]
        public int TagId { set; get; }
        public string TagCode{set;get;} = null!;
        public string? Title{set;get;}
        public string Description{set;get;} = null!;
        public string Slug{set;get;} = null!;
        public bool IsActive{set;get;}
        public DateTime CreatedAt{set;get;}

        public ICollection<ProductTag> ProductTags{set;get;} = new List<ProductTag>();

    }
}