using es;

public interface IProductTagRepository : IBaseRepository<ProductTag>
{
    Task<List<ProductTag>?> GetByProductId(int productId);
    Task<ProductTag?>GetProductTagAsync(int productId, int tagId);
}