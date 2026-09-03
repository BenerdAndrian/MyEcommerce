using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

public static class QueryableExtensions
{
    public static IQueryable<T> ApplyIncludes<T>(
    this IQueryable<T> query,
    Func<IQueryable<T>, IQueryable<T>>? include = null)
    where T : class
{
    return include == null
        ? query
        : include(query);
}

    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IQueryable<T> query,
        int page,
        int pageSize) where T : class
    {
        var totalItems = await query.CountAsync();

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResult<T>
        {
            Items = items,
            CurrentPage = page,
            PageSize = pageSize,
            TotalItems = totalItems,
            TotalPages = (int)Math.Ceiling(
                (double)totalItems / pageSize)
        };
    }

 public static IQueryable<T> ApplySort<T>(
    this IQueryable<T> query,
    bool descending,
    string? sortBy,
    Dictionary<string, Expression<Func<T, object>>> allowSortedField,
    Expression<Func<T, object>> defaultExpression)
{
    if (string.IsNullOrEmpty(sortBy))
        return query.OrderByDescending(defaultExpression);

    if (!allowSortedField.TryGetValue(sortBy, out var expression))
        return query.OrderByDescending(defaultExpression);

    return descending
        ? query.OrderByDescending(expression)
        : query.OrderBy(expression);
}

    public static IQueryable<T> ApplyFilter<T>(this IQueryable<T> query,bool condition, Expression<Func<T,bool>> expression)
    {
        if(!condition) return query;
        query = query.Where(expression);
        return query;
    }
}