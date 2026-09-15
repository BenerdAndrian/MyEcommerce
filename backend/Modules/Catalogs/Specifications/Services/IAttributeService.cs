public interface IAttributeService
{
    Task<AttributeResponseDto> CreateAttributeAsync(
        CreateAttributeDto dto);

    Task<List<AttributeResponseDto>> GetAllAttributesAsync();

    Task<AttributeResponseDto> GetAttributeByIdAsync(int id);

    Task<AttributeResponseDto> UpdateAttributeAsync(
        int id,
        UpdateAttributeDto dto);

    Task DeleteAttributeAsync(int id);
}