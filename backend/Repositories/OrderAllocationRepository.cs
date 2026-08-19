using ef;

public class OrderAllocationRepository : BaseRepository<OrderAllocation>, IOrderAllocationRepository
{
    public OrderAllocationRepository(StoreDbContext context) : base(context){}
}