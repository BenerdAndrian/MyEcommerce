using AutoMapper;
using es;

public class WishlistService : IWishlistService
{
    private readonly IWishlistRepository _wishlistRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IProductRepository _productRepository;
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IMapper _mapper;

    public WishlistService(
        IWishlistRepository wishlistRepository,
        IUnitOfWork unitOfWork,
        IProductRepository productRepository,
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        IMapper mapper)
    {
        _wishlistRepository = wishlistRepository;
        _unitOfWork = unitOfWork;
        _productRepository = productRepository;
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _mapper = mapper;
    }

    public async Task<List<WishlistItemResponseDto>> GetMyWishlist()
    {
        var userId = _currentUserService.UserId;
        var wishItems = await _wishlistRepository.GetByUserIdAsync(userId);
        var wishlistItems = wishItems.Select(x => new WishlistItemResponseDto
        {
            ProductId = x.ProductId,
            ProductName = x.Product.ProductName,
            PrimaryImage = x.Product.ProductImages.FirstOrDefault(x => x.IsPrimary)?.ImageUrl,
            MinPrice = x.Product.ProductVariants.Select(x => x.Price).DefaultIfEmpty(0m).Min(),
            MaxPrice = x.Product.ProductVariants.Select(x => x.Price).DefaultIfEmpty(0m).Max(),
            Description = x.Product.Description
        }).ToList();

        return wishlistItems;
    }

    public async Task<WishlistItemResponseDto> AddProductToWishlist(
     AddWishlistItemDto dto)
    {
        var userId = _currentUserService.UserId;

        var product = await _productRepository.GetProductByIdAsync(dto.ProductId);

        if (product == null)
            throw new NotFoundException("Không tìm thấy sản phẩm.");

        var existingItem = await _wishlistRepository
            .GetByUserIdAndProductIdAsync(userId, dto.ProductId);

        if (existingItem != null)
            throw new BadRequestException(
                "Sản phẩm này đã có trong wishlist.");

        var wishlistItem = new WishList
        {
            UserId = userId,
            ProductId = dto.ProductId
        };

        await _wishlistRepository.AddAsync(wishlistItem);

        await _unitOfWork.SaveChangesAsync();

        return new WishlistItemResponseDto
        {
            ProductId = product.Id,
            ProductName = product.ProductName,
            MinPrice = product.ProductVariants.Any()
                ? product.ProductVariants.Min(x => x.Price)
                : 0,
            MaxPrice = product.ProductVariants.Any()
                ? product.ProductVariants.Max(x => x.Price)
                : 0,
            PrimaryImage = product.ProductImages
                .FirstOrDefault(x => x.IsPrimary)?.ImageUrl
        };
    }

    public async Task RemoveProductFromWishlist(int productId)
    {
        var userId = _currentUserService.UserId;

        var wishlistItem = await _wishlistRepository
            .GetByUserIdAndProductIdAsync(userId, productId);

        if (wishlistItem == null)
            throw new NotFoundException(
                "Sản phẩm này không có trong wishlist.");

        _wishlistRepository.Delete(wishlistItem);

        await _unitOfWork.SaveChangesAsync();
    }

    // Riêng tư (user s15): chỉ chủ wishlist hoặc Admin; người khác nhận 404 như không tồn tại
    public async Task<WishlistResponseDto> GetWishlistByUserId(int userId)
    {
        if (userId != _currentUserService.UserId && !_currentUserService.IsInRole("Admin"))
            throw new NotFoundException("Không tìm thấy user.");

        var user = await _userRepository.GetByIdAsync(userId);

        if (user == null)
            throw new NotFoundException("Không tìm thấy user.");

        var wishlistItems = await _wishlistRepository
            .GetByUserIdAsync(userId);

        var items = wishlistItems.Select(x => new WishlistItemResponseDto
        {
            ProductId = x.ProductId,
            ProductName = x.Product.ProductName,

            MinPrice = x.Product.ProductVariants.Any()
                ? x.Product.ProductVariants.Min(v => v.Price)
                : 0,

            MaxPrice = x.Product.ProductVariants.Any()
                ? x.Product.ProductVariants.Max(v => v.Price)
                : 0,

            PrimaryImage = x.Product.ProductImages
                .FirstOrDefault(i => i.IsPrimary)?.ImageUrl
        }).ToList();

        return new WishlistResponseDto
        {
            UserId = userId,
            Items = items
        };
    }

    public async Task<int> CountByProductIdAsync(int productId)
    {
        if (await _productRepository.GetProductByIdAsync(productId) == null)
            throw new NotFoundException("Không tìm thấy sản phẩm.");
        return await _wishlistRepository.CountByProductIdAsync(productId);
    }

    // Admin: ai đã thêm sản phẩm vào wishlist (riêng tư với khách, user s15)
    public async Task<IEnumerable<UserResponseDto>> GetUsersByProductId(
    int productId)
    {
        var product = await _productRepository.GetProductByIdAsync(productId);

        if (product == null)
            throw new NotFoundException("Không tìm thấy sản phẩm.");

        var wishlistItems = await _wishlistRepository
            .GetByProductIdAsync(productId);

        var users = wishlistItems
            .Select(x => x.User)
            .ToList();

        return _mapper.Map<List<UserResponseDto>>(users);
    }
}