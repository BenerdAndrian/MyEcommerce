public interface IBaseRepository<T> where T : class
{
     public Task<List<T>> GetAllAsync(
    Func<IQueryable<T>, IQueryable<T>>? queryModifier = null);
     Task<T?> GetByIdAsync(
        int id,
        Func<IQueryable<T>, IQueryable<T>>? include = null);
     public Task UpdateAsync(T entity);
     public Task<T> AddAsync(T entity);
     public void Delete(T entity);
     public Task DeleteByIdAsync(int id);
}