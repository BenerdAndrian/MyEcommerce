public interface ITagService
{
    Task<IEnumerable<TagResponseDto>> GetAllTags();

    Task<TagDetailsResponseDto> GetTagById(int id);

    Task<IEnumerable<TagResponseDto>> GetTagsByProductId(int productId);

    Task CreateTag(CreateTagDto dto);

    Task UpdateTag(int id, UpdateTagDto dto);

    Task DeleteTag(int id);

    Task ActivateTag(int id);

    Task DeactivateTag(int id);

    Task AddTagToProduct(int productId, int tagId);

    Task RemoveTagFromProduct(int productId, int tagId);
}