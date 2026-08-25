public interface IRatingService
{
    Task<IEnumerable<RatingResponseDto>> GetAllRatings();

    Task<RatingResponseDto> GetRatingById(int id);

    Task<IEnumerable<RatingResponseDto>> GetRatingsByProductId(
        int productId);

    Task<IEnumerable<RatingResponseDto>> GetRatingsByUserId(
        int userId);

    Task<RatingResponseDto> CreateRating(
        int productId,
        CreateRatingDto dto);

    Task<RatingResponseDto> UpdateRating(
        int id,
        UpdateRatingDto dto);

    Task DeleteRating(int id);
}