using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("CampaignImages")]
    public class CampaignImage : Entity
    {
      
        public int CampaignId { set; get; }
        public virtual Campaign Campaign{set;get;} = null!;
        public string ImageUrl{set;get;} = null!;
        public string PublicId{set;get;} = null!;
        public string Title{set;get;} = null!;
        public string? Description{set;get;}
        public DateTime UploadedAt{set;get;}

    }
}