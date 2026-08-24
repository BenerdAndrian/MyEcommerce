using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("UserRanks")]
    public class UserRank
    {
        [Key]
        public int UserRankId { set; get; }
        public int UserId{set;get;}
        public virtual User User{set;get;} = null!;
        public int RankId{set;get;}
        public virtual Rank Rank{set;get;} = null!;
        public int CurrentPoints{set;get;}
        
        public DateTime? RecentUpRankAt{set;get;}
        public DateTime? RecentDownRankAt{set;get;}
        //expiredAt = null sẽ là rank hiện tại của user
        public DateTime? ExpiredAt{set;get;}


    }
}