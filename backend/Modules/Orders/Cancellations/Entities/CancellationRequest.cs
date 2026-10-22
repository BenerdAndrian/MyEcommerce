using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("CancellationRequest")]
    public class CancellationRequest : Entity
    {
       
        public int UserID{set;get;}
        [ForeignKey("UserID")]
        public virtual User User{set;get;} = null!;
        public int OrderId{set;get;} 
        public virtual Order Order{set;get;} = null!;
        public CancellationReasons Reason{set;get;}
        public string? Content{set;get;} 
        public CancellationRequestStates CancellationRequestState{set;get;}
        public DateTime RequestedAt{set;get;}

        // s15k (user duyệt): Admin từ chối phải ghi lý do; khách thấy trong yêu cầu + thông báo
        [StringLength(500)]
        public string? RejectReason { get; set; }
        public DateTime? RejectedAt { get; set; }


       
    }
}