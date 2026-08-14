using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("CancellationRequest")]
    public class CancellationRequest
    {
        [Key]
        public int CancellationRequestId{set;get;}
        public int UserID{set;get;}
        [ForeignKey("UserID")]
        public virtual User User{set;get;} = null!;
        public int OrderId{set;get;} 
        public virtual Order Order{set;get;} = null!;
        public CancellationReasons Reason{set;get;}
        public string? Content{set;get;} 
        public CancellationRequestStates CancellationRequestState{set;get;}
        public DateTime RequestedAt{set;get;}


       
    }
}