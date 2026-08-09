public interface IOptionValueService
{
    Task<OptionValueResponseDto> CreateAsync(
        int productOptionId,
        CreateOptionValueDto dto);

    Task<List<OptionValueResponseDto>> GetByProductOptionIdAsync(
        int productOptionId);

    Task<OptionValueResponseDto> GetByIdAsync(int id);

    Task<OptionValueResponseDto> UpdateAsync(
        int id,
        UpdateOptionValueDto dto);

    Task DeleteAsync(int id);
}