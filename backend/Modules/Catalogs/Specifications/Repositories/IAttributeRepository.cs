public interface IAttributeRepository
    : IBaseRepository<Attribute>
{
    Task<Attribute?> GetByNameAsync(string name);

    Task<bool> ExistsByNameAsync(string name, int? excludeId = null);
}