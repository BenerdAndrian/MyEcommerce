using es;

public interface ITagRepository : IBaseRepository<Tag>
{
    Task<Tag>GetTagByIdAsync(int tagId);
    Task<List<Tag>> GetByIDsAsync(List<int> tagIds);
    Task<Tag?> GetSameTag(string slug, string Title,string TagCode);
}