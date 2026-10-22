public class CancelRequestResponseDto
{
        public int CancellationRequestId{set;get;}
        public int UserID{set;get;}
        public int OrderId{set;get;} 
        public CancellationReasons Reason{set;get;}
        public string? Content{set;get;} 
        public CancellationRequestStates CancellationRequestState{set;get;}
        public DateTime RequestedAt{set;get;}
        // s15k: lý do Admin từ chối (null khi chưa từ chối)
        public string? RejectReason { get; set; }
        public DateTime? RejectedAt { get; set; }
}