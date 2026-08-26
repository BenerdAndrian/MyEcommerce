public class PagedResult<T> where T : class
{
    public List<T> Items{set;get;} = new List<T>();
    public int TotalPages{set;get;}
    public int CurrentPage{set;get;}
    public int PageSize{set;get;}
    public int TotalItems{set;get;}
}