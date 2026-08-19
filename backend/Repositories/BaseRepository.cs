using System.Data.Common;
using ef;
using Microsoft.EntityFrameworkCore;
using Polly;
// chứa các hàm CRUD... dùng chung của các repository, giảm code lặp
public class BaseRepository<T> : IBaseRepository<T> where T : class
{
    protected readonly StoreDbContext _storeDbContext;
    protected readonly DbSet<T> _dbSet;

    public BaseRepository(StoreDbContext storeDbContext)
    {
        _storeDbContext = storeDbContext;
        _dbSet = storeDbContext.Set<T>();
    }

    //getAll
    public async Task<List<T>> GetAllAsync()
    {
        return await _dbSet.ToListAsync();
    }
    //GetByID
    public async Task<T?> GetByIDAsync(int? id)
    {
        return await _dbSet.FindAsync(id); //tìm theo id primarykey
    }
    //UpdateByID
    public async Task UpdateAsync(T entity)
    {
        _dbSet.Update(entity);
    }
    //adding
    public async Task<T> AddAsync(T entity)
{
    Console.WriteLine("xin chào");

    try
    {
        await _dbSet.AddAsync(entity);

        Console.WriteLine("kết thúc");

        return entity;
    }
    catch (Exception ex)
    {
        Console.WriteLine("========== ADD ERROR ==========");
        Console.WriteLine(ex.ToString());
        Console.WriteLine("===============================");

        throw;
    }
}
    //delete Entity
    public async Task DeleteByIdAsync(int id)
    {
        var entity = await _dbSet.FindAsync(id);

        if (entity == null)
            throw new NotFoundException($"Không tìm thấy {typeof(T).Name} với ID {id}");

        _dbSet.Remove(entity);
    }
    

}