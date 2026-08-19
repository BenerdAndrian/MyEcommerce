using System.IdentityModel.Tokens.Jwt;
using AutoMapper;
using es;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.VisualBasic;

public class CartService : ICartService
{
    private readonly ICartRepository _cartRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly ICartItemRepository _cartItemRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public CartService(ICartRepository cartRepository, ICartItemRepository cartItemRepository, IMapper mapper, ICurrentUserService currentUserService, IUnitOfWork unitOfWork, IProductVariantRepository productVariantRepository)
    {
        _cartRepository = cartRepository;
        _cartItemRepository = cartItemRepository;
        _productVariantRepository = productVariantRepository;
        _mapper = mapper;
        _unitOfWork = unitOfWork;
        _currentUserService = currentUserService;
    }

    public async Task<List<CartItemResponseDto>> GetCartItemsAsync()
    {
        var userId = _currentUserService.UserId;
        System.Console.WriteLine($"kết đây userId: {userId}");
        var cart = await _cartRepository.GetByUserIdAsync(userId);
        if (cart == null) return [];
        var cartItems = await _cartItemRepository.GetCartItemsByCartId(cart.CartID);
        return _mapper.Map<List<CartItemResponseDto>>(cartItems);

    }

    public async Task<CartItemResponseDto> AddItemToCartAsync(
     AddToCartDto dto)
    {
        var userId = _currentUserService.UserId;

        // 1. Kiểm tra ProductVariant tồn tại
        var productVariant =
            await _productVariantRepository.GetByIDAsync(
                dto.ProductVariantId);

        if (productVariant == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm.");

        // 2. Lấy Cart của user
        var cart =
            await _cartRepository.GetByUserIdAsync(userId);

        // 3. Nếu chưa có Cart thì tạo
        if (cart == null)
        {
            cart = new Cart
            {
                UserID = userId,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            await _cartRepository.AddAsync(cart);

            // Cần CartID để tìm/tạo CartItem
            await _unitOfWork.SaveChangesAsync();
        }


        // 4. Kiểm tra ProductVariant đã có trong Cart chưa
        var cartItem =
            await _cartItemRepository
                .GetByCartIdAndProductVariantIdAsync(
                    cart.CartID,
                    dto.ProductVariantId);

        // 5. Chưa có → tạo CartItem
        if (cartItem == null)
        {
            cartItem = new CartItem
            {
                CartID = cart.CartID,
                ProductVariantID = dto.ProductVariantId,
                Quantity = dto.Quantity
            };

            await _cartItemRepository.AddAsync(cartItem);
        }
        // 6. Có rồi → cộng thêm quantity
        else
        {
            cartItem.Quantity += dto.Quantity;
        }

        // 7. Cart có thay đổi
        cart.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<CartItemResponseDto>(cartItem);
    }

    public async Task<CartItemResponseDto> UpdateCartItemQuantityAsync(int cartItemId, UpdateCartItemQuantityDto dto)
    {
        var userId = _currentUserService.UserId;
        var cart = await _cartRepository.GetByUserIdAsync(userId);
        if (cart == null) throw new NotFoundException("Không tìm thấy giỏ hàng của người dùng hiện tại.");
        var cartItem = await _cartItemRepository.GetByCartIdAndIdAsync(cart.CartID,cartItemId);
        if (cartItem == null) throw new NotFoundException("Sản phẩm cần cập nhật số lượng không tồn tại trong giỏ hàng hiện tại.");
        cartItem.Quantity = dto.Quantity;
        cart.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<CartItemResponseDto>(cartItem);

    }
    public async Task DeleteCartItemByIdAsync(int cartItemId)
    {
        var userId = _currentUserService.UserId;
        var cart = await _cartRepository.GetByUserIdAsync(userId);
        if (cart == null) throw new NotFoundException("Không tìm thấy giỏ hàng của người dùng hiện tại.");
        var cartItem = await _cartItemRepository.GetByCartIdAndIdAsync(cart.CartID,cartItemId);
        if (cartItem == null) throw new NotFoundException("Sản phẩm cần xóa số lượng không tồn tại trong giỏ hàng hiện tại.");
        await _cartItemRepository.DeleteByIdAsync(cartItemId);
        cart.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteAllCartItemsByIdAsync()
    {
        var userId = _currentUserService.UserId;
        var cart = await _cartRepository.GetByUserIdAsync(userId);
        if (cart == null) throw new NotFoundException("Không tìm thấy giỏ hàng của người dùng hiện tại.");
        var cartItems = await _cartItemRepository.GetCartItemsByCartId(cart.CartID);
        if (cartItems == null) return;
        await _cartItemRepository.DeleteByCartIdAsync(cart.CartID);
        cart.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();
    }
}