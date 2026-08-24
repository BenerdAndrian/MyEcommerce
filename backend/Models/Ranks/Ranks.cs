using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Ranks")]
    public class Rank
    {
        [Key]
        public int RankId { set; get; }
        public string RankName{set;get;} = null!;
        public int RequiredPoints{set;get;}
        //nullable khi rank ko hết hạn
        public int? ExpirationDays{set;get;}
        public bool IsActive{set;get;}
        public ICollection<UserRank> UserRanks{set;get;} = new List<UserRank>();


    }
}