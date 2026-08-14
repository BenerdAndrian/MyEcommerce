using ef;
using es;

public class CancelRequestRepository : BaseRepository<CancellationRequest>, ICancelRequestRepository
{
    public CancelRequestRepository(StoreDbContext context) : base(context){}
    
}