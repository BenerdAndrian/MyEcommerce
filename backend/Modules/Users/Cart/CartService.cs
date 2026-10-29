using System.IdentityModel.Tokens.Jwt;
using AutoMapper;
using es;
using InteractHub.Api.Infrastructure.Redis;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.VisualBasic;

public class CartService : ICartService
{
    private readonly ICartRepository _cartRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly ICartItemRepository _cartItemRepository;
    private readonly IInventoryService _inventoryService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IStockRepository _stockRepository;
    private readonly IPromotionEngine _promotionEngine;
    private readonly IRedisService _redisService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    private readonly ICouponCodeResolver _couponCodes;
    private readonly ICartAddOnService _addOns;
    private readonly ICartCheckoutLines _lines;
    private readonly IModifierService _modifiers;

    public CartService(ICartAddOnService addOns, ICartCheckoutLines lines, IModifierService modifiers, IInventoryService inventoryService,IStockRepository stockRepository,ICartRepository cartRepository, ICartItemRepository cartItemRepository, IMapper mapper, ICurrentUserService currentUserService, IUnitOfWork unitOfWork, IProductVariantRepository productVariantRepository, IPromotionEngine promotionEngine, IRedisService redisService, ICouponCodeResolver couponCodes)
    {
        _addOns = addOns;
        _lines = lines;
        _modifiers = modifiers;
        _couponCodes = couponCodes;
        _promotionEngine = promotionEngine;
        _redisService = redisService;
        _cartRepository = cartRepository;
        _inventoryService = inventoryService;
        _cartItemRepository = cartItemRepository;
        _stockRepository = stockRepository;
        _productVariantRepository = productVariantRepository;
        _mapper = mapper;
        _unitOfWork = unitOfWork;
        _currentUserService = currentUserService;
    }

    public async Task<List<CartItemResponseDto>> GetCartItemsAsync()
    {
        var userId = _currentUserService.UserId;
        var cart = await _cartRepository.GetByUserIdAsync(userId);
        if (cart == null) return [];
        var cartItems = await _cartItemRepository.GetCartItemsByCartId(cart.Id);
        var result = _mapper.Map<List<CartItemResponseDto>>(cartItems);
        await _addOns.FillAsync(result);
        await _lines.FillModifiersAsync(result);
        return result;

    }

//update quantity
public async Task<CartCalculationResponseDto?>
    UpdateCartItemQuantityAsync(
        int cartItemId,
        UpdateCartItemQuantityRequest request)
{
    var userId =
        _currentUserService.UserId;

    var cart =
        await _cartRepository.GetByUserIdAsync(userId);

    if (cart == null)
    {
        throw new NotFoundException(
            "Không tìm thấy giỏ hàng của người dùng hiện tại.");
    }

    var cartItem =
        await _cartItemRepository
            .GetByCartIdAndIdAsync(
                cart.Id,
                cartItemId);

    if (cartItem == null)
    {
        throw new NotFoundException(
            "Sản phẩm cần cập nhật số lượng không tồn tại " +
            "trong giỏ hàng hiện tại.");
    }

    // ============================================================
    // 1. VALIDATE + UPDATE QUANTITY
    // ============================================================

    await UpdateQuantityAsync(
        cartItem,
        request.Quantity);

    cart.UpdatedAt =
        DateTime.UtcNow;

    await _unitOfWork.SaveChangesAsync();


    // ============================================================
    // 2. CHECK SELECTED
    // ============================================================

    var isSelected =
        request.SelectedCartItemIds
            .Contains(cartItemId);

    // Item không được selected
    // → chỉ update DB, không recalculate promotion
    if (!isSelected)
        return null;


    // ============================================================
    // 3. GET SELECTED CART ITEMS
    // ============================================================

    var selectedItems =
        await _cartItemRepository
            .GetCartItemsByIdsAsync(
                cart.Id,
                request.SelectedCartItemIds);

    selectedItems =
        selectedItems
            .Where(x => x.Quantity > 0)
            .ToList();


    // ============================================================
    // 4. RECALCULATE
    // ============================================================

    return await RecalculateSelectedItemsAsync(
        selectedItems,
        request.Implementations);
}

//update quantity(khi item ko đc chọn)
private async Task<CartItem> UpdateQuantityAsync(
    CartItem cartItem,
    int quantity)
{
    var totalAvailableQuantity =
        await _inventoryService
            .GetTotalAvailableQuantityFromAllWarehousesAsync(
                cartItem.ProductVariantID);
    // 1d-online: các dòng khác của cùng món (cấu hình khác) dùng chung tồn
    var otherLines = (await _cartItemRepository.GetByCartIdAndVariantAsync(cartItem.CartID, cartItem.ProductVariantID))
        .Where(x => x.Id != cartItem.Id).Sum(x => x.Quantity);
    totalAvailableQuantity = Math.Max(0, totalAvailableQuantity - otherLines);

    if (quantity > totalAvailableQuantity)
    {
        throw new BadRequestException(
            $"Số lượng sản phẩm không được vượt quá số lượng tồn kho. " +
            $"Tối đa {totalAvailableQuantity}.");
    }

    cartItem.Quantity = quantity;

    return cartItem;
}

//hàm apply voucher/coupon cho cartitem đã chọn
    public async Task<CartCalculationResponseDto>
    ApplyVoucherOrCouponAsync( List<PromotionImplementation> implementations,
        PromotionImplementation newImplementation)
{
    await _couponCodes.ResolveAsync(newImplementation);
    var userId = _currentUserService.UserId;

    var cacheKey =
        GetCartCalculationCacheKey(userId);

    var cache =
        await _redisService.GetAsync<CartCalculationCache>(
            cacheKey);

    if (cache == null)
    {
        throw new BadRequestException(
            "Giỏ hàng chưa được tính toán.");
    }

    if (cache.Items.Count == 0)
    {
        throw new BadRequestException(
            "Không có sản phẩm nào được chọn.");
    }

    var orderItems =
        cache.Items
            .Select(x => new OrderItemDto
            {
                ProductVariantId = x.ProductVariantId,
                Quantity = x.Quantity
            })
            .ToList();

   

    var promotionResult =
        await _promotionEngine.ApplyUserPromotionAsync(
            orderItems,
            cache.AutoPromotions,
            implementations,
            newImplementation,
            userId);

    var evaluation =
        promotionResult.Evaluation;

    var updatedCache =
        new CartCalculationCache
        {
            UserId = userId,

            // QUAN TRỌNG:
            // Auto promotion cũ được giữ nguyên,
            // không evaluate lại.
            AutoPromotions =
                cache.AutoPromotions,

            Items =
                evaluation.Items,

            CartItemIds =
                cache.CartItemIds,

            Order =
                evaluation.Order,

            TotalDiscountAmount =
                evaluation.TotalDiscountAmount,

            DiscountOnShipping =
                evaluation.DiscountOnShipping,

            FreeShipping =
                evaluation.FreeShipping,

            OrderRewards =
                evaluation.OrderRewards,

            // Voucher/coupon user đã áp dụng (cũ + mới), để checkout từ giỏ dùng lại
            UserAppliedImplementations =
                implementations
                    .Append(newImplementation)
                    .ToList(),

            CalculatedAt =
                DateTime.UtcNow
        };

    await _redisService.SetAsync(
        cacheKey,
        updatedCache,
        TimeSpan.FromMinutes(30));

    return MapCartCalculationResponse(updatedCache);
}
    public async Task<CartItemResponseDto> AddItemToCartAsync(
     AddToCartDto dto)
    {
        var userId = _currentUserService.UserId;

        // 1. Kiểm tra ProductVariant tồn tại
        // Kèm Product để kiểm "còn bán" (variant + sản phẩm đang bán)
        var productVariant =
            (await _productVariantRepository.GetAllProductVariantByIdsAsync(
                [dto.ProductVariantId])).FirstOrDefault();

        if (productVariant == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm.");

        if (!ProductAvailability.IsSellable(productVariant))
            throw new BadRequestException(ProductAvailability.NotSellableMessage);
        
        var totalAvailableQuantity = await _inventoryService.GetTotalAvailableQuantityFromAllWarehousesAsync(dto.ProductVariantId);
        if(dto.Quantity>totalAvailableQuantity) throw new BadRequestException("Số lượng sản phẩm phải nhỏ hơn hoặc bằng số lượng còn tồn trong kho.");
        // 1d-online: tùy chọn chế biến của dòng (nhóm gắn món, mặc định điền vào) → khóa cấu hình
        var choices = await ResolveChoicesAsync(productVariant.ProductID, dto.ModifierOptionIds);
        var modifierKey = ModifierRules.Key(choices);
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


        // 4. Món đã có trong giỏ: các dòng (mỗi dòng một cấu hình) dùng chung tồn; dòng cùng cấu hình → cộng số lượng
        var sameVariant = await _cartItemRepository.GetByCartIdAndVariantAsync(cart.Id, dto.ProductVariantId);
        var inCart = sameVariant.Sum(x => x.Quantity);
        if (inCart + dto.Quantity > totalAvailableQuantity)
            throw new BadRequestException($"Hiện trong giỏ hàng của bạn đã có {inCart} sản phẩm, bạn chỉ có thể thêm tối đa {Math.Max(0, totalAvailableQuantity - inCart)} sản phẩm nữa.");
        var cartItem = sameVariant.FirstOrDefault(x => x.ModifierKey == modifierKey);

        // 5. Chưa có dòng cấu hình này → tạo CartItem
        if (cartItem == null)
        {
            cartItem = new CartItem
            {
                CartID = cart.Id,
                ProductVariantID = dto.ProductVariantId,
                Quantity = dto.Quantity,
                ModifierKey = modifierKey,
                Modifiers = choices.Select(x => new CartItemModifier { ModifierOptionId = x.OptionId }).ToList()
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

        var response = _mapper.Map<CartItemResponseDto>(cartItem);
        await _lines.FillModifiersAsync([response]);
        return response;
    }

    // s15v 1d-online: đổi tùy chọn chế biến của một dòng giỏ; trùng cấu hình với dòng khác của cùng món → 409 (đổi số lượng dòng đó)
    public async Task<CartItemResponseDto> SetItemModifiersAsync(int cartItemId, List<int>? optionIds)
    {
        var cart = await _cartRepository.GetByUserIdAsync(_currentUserService.UserId)
            ?? throw new NotFoundException("Không tìm thấy giỏ hàng của người dùng hiện tại.");
        var lines = await _cartItemRepository.GetByCartIdAndIdAsync(cart.Id, cartItemId) is { } found
            ? await _cartItemRepository.GetByCartIdAndVariantAsync(cart.Id, found.ProductVariantID)
            : throw new NotFoundException("Không tìm thấy sản phẩm trong giỏ hàng.");
        var cartItem = lines.Single(x => x.Id == cartItemId);
        var productId = (await _productVariantRepository.GetAllProductVariantByIdsAsync([cartItem.ProductVariantID])).Single().ProductID;
        var choices = await ResolveChoicesAsync(productId, optionIds);
        var key = ModifierRules.Key(choices);
        if (lines.Any(x => x.Id != cartItemId && x.ModifierKey == key))
            throw new ConflictException("Giỏ đã có dòng cùng món với đúng cách làm này: đổi số lượng của dòng đó.");
        cartItem.ModifierKey = key;
        cartItem.Modifiers.Clear();
        foreach (var choice in choices)
            cartItem.Modifiers.Add(new CartItemModifier { ModifierOptionId = choice.OptionId });
        cart.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();
        var response = (await GetCartItemsAsync()).Single(x => x.CartItemID == cartItemId);
        return response;
    }

    private async Task<List<ResolvedModifierChoice>> ResolveChoicesAsync(int productId, IReadOnlyList<int>? optionIds) =>
        ModifierRules.Resolve((await _modifiers.SnapshotsAsync([productId])).GetValueOrDefault(productId) ?? [], optionIds);

//select/deselect cart item: chỉ tin các CartItemId client gửi lên,
//số lượng/sản phẩm luôn lấy lại từ DB của cart hiện tại
public async Task<CartCalculationResponseDto>
    SelectCartItemsAsync(
        List<int> cartItemIds,
        List<PromotionImplementation> implementations)
{
    var userId = _currentUserService.UserId;

    var cart =
        await _cartRepository.GetByUserIdAsync(userId);

    if (cart == null)
    {
        throw new NotFoundException(
            "Không tìm thấy giỏ hàng của người dùng hiện tại.");
    }

    var selectedItems =
        await _cartItemRepository
            .GetCartItemsByIdsAsync(
                cart.Id,
                cartItemIds.Distinct().ToList());

    return await RecalculateSelectedItemsAsync(
        selectedItems,
        implementations);
}

private async Task<CartCalculationResponseDto>
    RecalculateSelectedItemsAsync(
        List<CartItem> items,
        List<PromotionImplementation> implementations)
{
    var userId = _currentUserService.UserId;

    var cacheKey =
        GetCartCalculationCacheKey(userId);

    // Không có sản phẩm được chọn
    if (items == null || items.Count == 0)
    {
        await _redisService.DeleteAsync(cacheKey);

        return new CartCalculationResponseDto();
    }

    // Chỉ lấy những item thực sự có số lượng > 0
    var selectedItems =
        items
            .Where(x => x.Quantity > 0)
            .ToList();

    // Không còn item hợp lệ
    if (selectedItems.Count == 0)
    {
        await _redisService.DeleteAsync(cacheKey);

        return new CartCalculationResponseDto();
    }

    // CartItem -> OrderItemDto (1d-online: khuyến mại tính theo tổng của món — các dòng cùng món gộp)
    var orderItems =
        selectedItems
            .GroupBy(x => x.ProductVariantID)
            .Select(g => new OrderItemDto
            {
                ProductVariantId = g.Key,
                Quantity = g.Sum(x => x.Quantity)
            })
            .ToList();

    // Recalculate:
    // - Evaluate Auto Promotions
    // - Evaluate existing User Applied Promotions
    // - Resolve User Applied Promotion conflicts
    // - Calculate final promotion result
    var promotionResult =
        await _promotionEngine.RecalculatePromotionsAsync(
            orderItems,
            implementations,
            userId);

    var evaluation =
        promotionResult.Evaluation;

    // Tạo snapshot calculation để lưu Redis
    var cache =
        new CartCalculationCache
        {
            UserId = userId,

            // Lưu lại Auto Promotions để dùng lại
            // khi user Apply Voucher/Coupon.
            AutoPromotions =
                promotionResult.AutoPromotions,

            Items =
                evaluation.Items,

            CartItemIds =
                selectedItems.Select(x => x.Id).ToList(),

            Order =
                evaluation.Order,

            TotalDiscountAmount =
                evaluation.TotalDiscountAmount,

            DiscountOnShipping =
                evaluation.DiscountOnShipping,

            FreeShipping =
                evaluation.FreeShipping,

            OrderRewards =
                evaluation.OrderRewards,

            // Voucher/coupon user đã áp dụng, để checkout từ giỏ dùng lại
            UserAppliedImplementations =
                implementations,

            CalculatedAt =
                DateTime.UtcNow
        };

    // Lưu calculation result vào Redis
    await _redisService.SetAsync(
        cacheKey,
        cache,
        TimeSpan.FromMinutes(30));

    // Trả dữ liệu dành cho frontend
    return MapCartCalculationResponse(cache);
}

   

  public async Task<CartCalculationResponseDto?>
    RemoveCartItemAsync(
        int cartItemId,
        List<int> selectedCartItemIds,
        List<PromotionImplementation> implementations)
{
    var userId =
        _currentUserService.UserId;

    var cart =
        await _cartRepository.GetByUserIdAsync(userId);

    if (cart == null)
    {
        throw new NotFoundException(
            "Không tìm thấy giỏ hàng của người dùng hiện tại.");
    }

    var cartItem =
        await _cartItemRepository
            .GetByCartIdAndIdAsync(
                cart.Id,
                cartItemId);

    if (cartItem == null)
    {
        throw new NotFoundException(
            "Sản phẩm cần xóa không tồn tại " +
            "trong giỏ hàng hiện tại.");
    }

    // ============================================================
    // 1. CHECK SELECTED TRƯỚC KHI XÓA
    // ============================================================

    var isSelected =
        selectedCartItemIds.Contains(cartItemId);


    // ============================================================
    // 2. DELETE CART ITEM
    // ============================================================

    await _cartItemRepository.DeleteByIdAsync(
        cartItemId);

    cart.UpdatedAt =
        DateTime.UtcNow;

    await _unitOfWork.SaveChangesAsync();


    // ============================================================
    // 3. KHÔNG SELECTED
    // ============================================================

    if (!isSelected)
        return null;


    // ============================================================
    // 4. SELECTED → LẤY LẠI CÁC SELECTED ITEMS
    // ============================================================

    var remainingSelectedItemIds =
        selectedCartItemIds
            .Where(id => id != cartItemId)
            .ToList();

    // Không còn selected item
    if (remainingSelectedItemIds.Count == 0)
    {
        var cacheKey =
            GetCartCalculationCacheKey(userId);

        await _redisService.DeleteAsync(cacheKey);

        return new CartCalculationResponseDto();
    }

    var selectedItems =
        await _cartItemRepository
            .GetCartItemsByIdsAsync(
                cart.Id,
                remainingSelectedItemIds);

    selectedItems =
        selectedItems
            .Where(x => x.Quantity > 0)
            .ToList();


    // ============================================================
    // 5. RECALCULATE
    // ============================================================

    if (selectedItems.Count == 0)
    {
        var cacheKey =
            GetCartCalculationCacheKey(userId);

        await _redisService.DeleteAsync(cacheKey);

        return new CartCalculationResponseDto();
    }

    return await RecalculateSelectedItemsAsync(
        selectedItems,
        implementations);
}

     public async Task DeleteAllCartItemsCore()
    {
        var userId = _currentUserService.UserId;
        var cart = await _cartRepository.GetByUserIdAsync(userId);
        // Chưa có giỏ = giỏ rỗng: xóa hết là no-op (idempotent)
        if (cart == null) return;
        var cartItems = await _cartItemRepository.GetCartItemsByCartId(cart.Id);
        if (cartItems == null) return;
        await _cartItemRepository.DeleteByCartIdAsync(cart.Id);
        cart.UpdatedAt = DateTime.UtcNow;
    }
    
    public async Task DeleteAllCartItemsByIdAsync()
    {
        await DeleteAllCartItemsCore();
        await _unitOfWork.SaveChangesAsync();
    }
   
private static string GetCartCalculationCacheKey(int userId)
{
    return RedisKeys.CartCalculation(userId);
}

private CartCalculationResponseDto
    MapCartCalculationResponse(
        CartCalculationCache cache)
{
    return new CartCalculationResponseDto
    {
        Items = cache.Items,

        Order = cache.Order,

        TotalDiscountAmount =
            cache.TotalDiscountAmount,

        DiscountOnShipping =
            cache.DiscountOnShipping,

        FreeShipping =
            cache.FreeShipping,

        OrderRewards =
            cache.OrderRewards ?? [],

        CalculatedAt =
            cache.CalculatedAt
    };
}
}