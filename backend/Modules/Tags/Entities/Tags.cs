using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Tags")]
    public class Tag : BaseEntity
    {
       
        public string TagCode{set;get;} = null!;
        public string? Title{set;get;}
        public string Description{set;get;} = null!;
        public string Slug{set;get;} = null!;
        public bool IsActive{set;get;}

        public ICollection<ProductTag> ProductTags{set;get;} = new List<ProductTag>();

    }
}