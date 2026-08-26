using ef;

public class ReportTargetRepository
    : BaseRepository<ReportTarget>,
      IReportTargetRepository
{

    public ReportTargetRepository(StoreDbContext context)
        : base(context)
    {
    }
}