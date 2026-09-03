using System.Linq.Expressions;

namespace InteractHub.Application.Common.Query;

public class QueryOptions<T>
{
    public List<Expression<Func<T, bool>>> Filters { get; } = [];

    public Expression<Func<T, bool>>? Search { get; set; }

    public Expression<Func<T, object>>? Sort { get; set; }

    public bool Descending { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}