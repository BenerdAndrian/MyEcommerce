using es;

public interface IProductTagRepository : IBaseRepository<ProductTag>
{
    
    Task<List<ProductTag>> GetAllTagsFromItemIds(List<int> productIds);
    Task<List<ProductTag>?> GetByProductId(int productId);
    Task<ProductTag?>GetProductTagAsync(int productId, int tagId);
}