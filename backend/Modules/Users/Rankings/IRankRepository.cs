using es;

public interface IRankRepository : IBaseRepository<Rank>
{
    Task<Rank?> GetRankByIdAsync(int id);

    Task<List<Rank>> GetAllRanksAsync();
    
    Task<Rank?> GetByNameAsync(string rankName);

    Task<bool> IsDuplicatedRank(int rankId, string RankName);
   
}