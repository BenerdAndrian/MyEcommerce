using es;

  public interface IRankService
{
    Task<IEnumerable<RankResponseDto>> GetAllRanks();

    Task<RankResponseDto> GetRankById(int id);

    Task<IEnumerable<UserResponseDto>> GetUsersByRankId(int id);

    Task<RankResponseDto> CreateRank(CreateRankDto dto);

    Task<RankResponseDto> UpdateRank(
        int id,
        UpdateRankDto dto);

    Task DeleteRank(int id);

    Task ActivateRank(int id);

    Task DeactivateRank(int id);

    Task<IEnumerable<UserRankResponseDto>> GetAllUserRanks();

    Task<RankResponseDto> GetCurrentUserRank(int userId);

    Task<IEnumerable<UserRankResponseDto>> GetUserRankHistory(
        int userId);
}
