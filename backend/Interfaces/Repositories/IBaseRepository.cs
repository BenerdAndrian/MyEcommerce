public interface IBaseRepository<T> where T : class
{
     public Task<List<T>> GetAllAsync();
     public Task<T?> GetByIDAsync(int? id);
     public Task UpdateAsync(T entity);
     public Task<T> AddAsync(T entity);
     public void Delete(T entity);
     public Task DeleteByIdAsync(int id);
}