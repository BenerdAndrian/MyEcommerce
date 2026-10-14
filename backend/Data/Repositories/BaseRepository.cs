using System.Data.Common;
using System.Linq.Expressions;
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

//xóa entity đang đc tracking
    public void Delete(T entity)
    {
         _dbSet.Remove(entity);
    }
    public async Task<List<T>> GetAllAsync(
    Func<IQueryable<T>, IQueryable<T>>? queryModifier = null)
{
    IQueryable<T> query = _dbSet.AsNoTracking();

    if (queryModifier != null)
        query = queryModifier(query);

    return await query.ToListAsync();
}
    //GetByID: có tracking, để các service theo kiểu load → sửa → SaveChanges
    //lưu được thay đổi (giống GetByIDAsync/FindAsync cũ).
   public async Task<T?> GetByIdAsync(
        int id,
        Func<IQueryable<T>, IQueryable<T>>? include = null)
    {
        IQueryable<T> query = _dbSet
            .ApplyIncludes(include);

        return await query.FirstOrDefaultAsync(
            x => EF.Property<int>(x, "Id") == id
        );
    }
    //UpdateByID
    public async Task UpdateAsync(T entity)
    {
        _dbSet.Update(entity);
    }
    //adding
    public async Task<T> AddAsync(T entity)
{

    try
    {
        await _dbSet.AddAsync(entity);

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
    
 public async Task<List<T>> FindAsync(
        Expression<Func<T, bool>> predicate,
        Func<IQueryable<T>, IQueryable<T>>? include = null)
    {
        IQueryable<T> query = _dbSet
            .AsNoTracking()
            .Where(predicate)
            .ApplyIncludes(include);

        return await query.ToListAsync();
    }
}