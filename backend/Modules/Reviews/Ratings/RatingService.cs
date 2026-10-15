using AutoMapper;
using es;

public class RatingService : IRatingService
{
    private readonly IRatingRepository _ratingRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IProductRepository _productRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IPurchaseVerifier _purchaseVerifier;
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IMapper _mapper;

    public RatingService(
        IRatingRepository ratingRepository,
        IUnitOfWork unitOfWork,
        IOrderRepository orderRepository, IPurchaseVerifier purchaseVerifier,
        IProductRepository productRepository,
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        IMapper mapper)
    {
        _ratingRepository = ratingRepository;
        _orderRepository = orderRepository;
        _purchaseVerifier = purchaseVerifier;
        _unitOfWork = unitOfWork;
        _productRepository = productRepository;
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _mapper = mapper;
    }

    public async Task<IEnumerable<RatingResponseDto>> GetAllRatings()
    {
        var ratings = await _ratingRepository.GetAllRatingsAsync();
        return ratings.Select(x=>new RatingResponseDto
        {
            RatingID = x.Id,
            ProductID = x.ProductID,
            Score = x.Score,
            Username = x.user.UserName,
            AvatarUrl = x.user.AvatarUrl,
            CreatedAt = x.CreatedAt,
            UpdatedAt = x.UpdatedAt,
        });
    }

    public async Task<RatingResponseDto> GetRatingById(int id)
    {
        var rating =await _ratingRepository.GetRatingById(id);
        if(rating == null) throw new NotFoundException("không tìm thấy rating hiện tại.");
        return new RatingResponseDto
        {
             RatingID = rating.Id,
            ProductID = rating.ProductID,
            Score = rating.Score,
            Username = rating.user.UserName,
            AvatarUrl = rating.user.AvatarUrl,
            CreatedAt = rating.CreatedAt,
            UpdatedAt = rating.UpdatedAt,
        };
    }

    public async Task<IEnumerable<RatingResponseDto>> GetRatingsByProductId(
        int productId)
    {
        var product = await _productRepository.GetByIdAsync(productId);
        if(product == null) throw new NotFoundException("không tìm thấy sản phẩm.");
        var ratings = await _ratingRepository.GetByProductIdAsync(productId);
        return ratings.Select(x=> new RatingResponseDto
        {
            RatingID = x.Id,
            ProductID = x.ProductID,
            Score = x.Score,
            Username = x.user.UserName,
            AvatarUrl = x.user.AvatarUrl,
            CreatedAt = x.CreatedAt,
            UpdatedAt = x.UpdatedAt,
        }).ToList();
    }

    public async Task<IEnumerable<RatingResponseDto>> GetRatingsByUserId(
        int userId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if(user == null) throw new NotFoundException("Không tìm thấy thông tin user.");
        var ratings = await _ratingRepository.getByUserIdAsync(userId);
          return ratings.Select(x=> new RatingResponseDto
        {
            RatingID = x.Id,
            ProductID = x.ProductID,
            Score = x.Score,
            Username = x.user.UserName,
            AvatarUrl = x.user.AvatarUrl,
            CreatedAt = x.CreatedAt,
            UpdatedAt = x.UpdatedAt,
        }).ToList();
    }

    public async Task<RatingResponseDto> CreateRating(
        int productId,
        CreateRatingDto dto)
    {
        var userId = _currentUserService.UserId;
        var user = await _userRepository.GetByIdAsync(userId);
        if(user == null) throw new NotFoundException("Không tìm thấy thông tin người dùng.");
        // Mỗi user 1 đánh giá / sản phẩm. Trước đây kiểm tra list (luôn khác null) → không ai tạo được đánh giá (s13)
        var userRatings = await _ratingRepository.getByUserIdAsync(userId);
        if(userRatings?.Any(x => x.ProductID == productId) == true) throw new BadRequestException("Bạn đã đánh giá cho sản phẩm này, hãy cập nhật lại chứ ko thể thêm đánh giá.");
        var product = await _productRepository.GetByIdAsync(productId);
        if(product == null) throw new NotFoundException("không tìm thấy sản phẩm.");
        var HasPurchased = await _purchaseVerifier.HasPurchasedAsync(userId, product.Id);
        if(!HasPurchased) throw new BadRequestException("Bạn chưa mua sản phẩm này nên không được đánh giá.");
        if(dto.Score<1 || dto.Score>5) throw new BadRequestException("Số điểm rating không đúng.(1-5)");

        var newRating = new Rating
        {
            UserID = userId,
            ProductID = productId,
            Score = dto.Score,
            CreatedAt = DateTime.UtcNow,
        };
        await _ratingRepository.AddAsync(newRating);
        await _unitOfWork.SaveChangesAsync();
        // Không có map Rating → RatingResponseDto (profile chỉ map UserRating): dựng như UpdateRating (trước đây 500 sau khi đã lưu)
        return new RatingResponseDto
        {
            RatingID = newRating.Id,
            ProductID = newRating.ProductID,
            Score = newRating.Score,
            Username = user.UserName,
            AvatarUrl = user.AvatarUrl,
            CreatedAt = newRating.CreatedAt
        };
    }

    public async Task<RatingResponseDto> UpdateRating(
        int id,
        UpdateRatingDto dto)
    {
        var userId = _currentUserService.UserId;
        var user = await _userRepository.GetByIdAsync(userId);
       var rating = await _ratingRepository.GetByIdAsync(id);
       if(rating == null) throw new NotFoundException("Không tìm thấy rating.");
       if(rating.UserID != userId) throw new ForbiddenException("Bạn ko có quyền sửa rating của người khác.");
       var HasPurchased = await _purchaseVerifier.HasPurchasedAsync(userId, rating.ProductID);
        if(!HasPurchased) throw new BadRequestException("Bạn chưa mua sản phẩm này nên không được đánh giá.");
       if(dto.Score<1 || dto.Score>5) throw new BadRequestException("Số điểm rating không đúng.(1-5)");
       rating.Score = dto.Score;
       rating.UpdatedAt = DateTime.UtcNow;
       await _unitOfWork.SaveChangesAsync();
       return new RatingResponseDto
       {
            RatingID = rating.Id,
            ProductID = rating.ProductID,
            Score = dto.Score,
            Username = user.UserName,
            AvatarUrl = user.AvatarUrl,
            CreatedAt = rating.CreatedAt,
            UpdatedAt = rating.UpdatedAt,
       };
    }

    public async Task DeleteRating(int id)
    {
        var userId = _currentUserService.UserId;
       var rating =await _ratingRepository.GetByIdAsync(id);
       if(rating == null) throw new NotFoundException("Không tìm thấy rating.");
       if(rating.UserID != userId) throw new ForbiddenException("Bạn ko có quyền xóa rating của người khác.");
       await _ratingRepository.DeleteByIdAsync(id);
       await _unitOfWork.SaveChangesAsync();
    }
}