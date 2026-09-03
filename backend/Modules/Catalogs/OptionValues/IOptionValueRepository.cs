using es;

public interface IOptionValueRepository
    : IBaseRepository<OptionValue>
{
    Task <List<OptionValue>> GetByIdWithProductOptionsAsync(List<int> optionValueIds);
    Task<List<OptionValue>> GetByProductOptionIdAsync(
        int productOptionId);

    Task<bool> ExistsAsync(
        int productOptionId,
        string value);

    Task<List<OptionValue>> GetByIdsAsync(List<int> ids);
    
    
}