using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("ProductTags")]
    public class ProductTag : Entity
    {
       
        public int ProductId{set;get;}
        public virtual Product Product{set;get;}=null!;
        public int TagId{set;get;}
        public virtual Tag Tag{set;get;} = null!;

    }
}