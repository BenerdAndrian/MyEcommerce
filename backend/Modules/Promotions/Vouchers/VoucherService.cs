using AutoMapper;
using es;

public class VoucherService : IVoucherService
{
    private readonly IVoucherRepository _voucherRepository;
    private readonly IPromotionRepository _promotionRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUserVoucherRepository _userVoucherRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    private static readonly HashSet<string>
        AllowedSortFields =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "VoucherName",
                "VoucherCode",
                "StartedAt",
                "EndedAt",
                "CreatedAt",
                "UsedCount",
                "PromotionVoucherId"
            };

    public VoucherService(
        IVoucherRepository voucherRepository,
        IPromotionRepository promotionRepository,
        IOrderRepository orderRepository,
        IUserRepository userRepository,
        IUserVoucherRepository userVoucherRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _voucherRepository = voucherRepository;
        _promotionRepository = promotionRepository;
        _orderRepository = orderRepository;
        _userRepository = userRepository;
        _userVoucherRepository = userVoucherRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    // =========================================================
    // GET ALL
    // =========================================================

    public async Task<PagedResult<VoucherResponseDto>>
        GetAllVouchers(QueryVoucherDto dto)
    {
        ValidateQuery(dto);

        NormalizeQuery(dto);

        return await _voucherRepository
            .QueryVouchers(dto);
    }

    // =========================================================
    // GET BY ID
    // =========================================================

    public async Task<VoucherDetailResponseDto>
        GetVoucherById(int id)
    {
        ValidateId(id);

        var voucher =
            await _voucherRepository
                .GetVoucherByIdAsync(id);

        if (voucher == null)
        {
            throw new NotFoundException(
                "Không tìm thấy voucher.");
        }

        return _mapper.Map<VoucherDetailResponseDto>(
            voucher);
    }

    // =========================================================
    // GET ORDERS
    // =========================================================

    public async Task<IEnumerable<OrderResponseDto>>
        GetVoucherOrders(int id)
    {
        ValidateId(id);

        await EnsureVoucherExists(id);

        var orders =
            await _orderRepository
                .GetVoucherOrdersByVoucherIdAsync(id);

        return _mapper.Map<List<OrderResponseDto>>(
            orders);
    }

    // =========================================================
    // GET USERS
    // =========================================================

    public async Task<IEnumerable<UserVoucherResponseDto>>
        GetVoucherUsers(int id)
    {
        ValidateId(id);

        await EnsureVoucherExists(id);

        var userVouchers =
            await _userVoucherRepository
                .GetByVoucherIdAsync(id);

        return _mapper.Map<List<UserVoucherResponseDto>>(
            userVouchers);
    }

    // =========================================================
    // CREATE
    // =========================================================

    public async Task<VoucherResponseDto>
        CreateVoucher(CreateVoucherDto dto)
    {
        NormalizeCreateDto(dto);

        ValidateCreateVoucher(dto);

        var promotion =
            await _promotionRepository
                .GetPromotionById(dto.PromotionId);

        if (promotion == null)
        {
            throw new NotFoundException(
                "Không tìm thấy promotion.");
        }

        ValidateVoucherAgainstPromotion(
            dto.StartedAt,
            dto.EndedAt,
            dto.ValidTimeDays,
            promotion);

        if (await _voucherRepository
            .VoucherNameExistsAsync(dto.VoucherName))
        {
            throw new BadRequestException(
                "Tên voucher đã tồn tại.");
        }

        if (await _voucherRepository
            .VoucherCodeExistsAsync(dto.VoucherCode))
        {
            throw new BadRequestException(
                "Voucher code đã tồn tại.");
        }

        var voucher =
            _mapper.Map<PromotionVoucher>(dto);

        voucher.CreatedAt =
            DateTime.UtcNow;

        voucher.UsedCount = 0;

        await _voucherRepository
            .AddAsync(voucher);

        await _unitOfWork
            .SaveChangesAsync();

        return _mapper.Map<VoucherResponseDto>(
            voucher);
    }

    // =========================================================
    // UPDATE
    // =========================================================

    public async Task<VoucherResponseDto>
        UpdateVoucher(
            int id,
            UpdateVoucherDto dto)
    {
        ValidateId(id);

        NormalizeUpdateDto(dto);

        var voucher =
            await _voucherRepository
                .GetVoucherByIdAsync(id);

        if (voucher == null)
        {
            throw new NotFoundException(
                "Không tìm thấy voucher.");
        }

        var promotion =
            await _promotionRepository
                .GetPromotionById(voucher.PromotionId);

        if (promotion == null)
        {
            throw new NotFoundException(
                "Promotion của voucher không tồn tại.");
        }

        ValidateUpdateVoucher(
            dto,
            voucher);

        ValidateVoucherAgainstPromotion(
            dto.StartedAt,
            dto.EndedAt,
            dto.ValidTimeDays,
            promotion);

        if (await _voucherRepository
            .VoucherNameExistsAsync(
                dto.VoucherName,
                id))
        {
            throw new BadRequestException(
                "Tên voucher đã tồn tại.");
        }

        if (await _voucherRepository
            .VoucherCodeExistsAsync(
                dto.VoucherCode,
                id))
        {
            throw new BadRequestException(
                "Voucher code đã tồn tại.");
        }

        // =====================================================
        // USED VOUCHER
        // =====================================================

        if (voucher.UsedCount > 0)
        {
            // Không thay đổi dữ liệu ảnh hưởng
            // đến meaning của voucher đã được sử dụng.

            voucher.VoucherName =
                dto.VoucherName;

            voucher.VoucherCode =
                dto.VoucherCode;

            voucher.Description =
                dto.Description;

            voucher.IsActive =
                dto.IsActive;

            await _unitOfWork
                .SaveChangesAsync();

            return _mapper.Map<VoucherResponseDto>(
                voucher);
        }

        // =====================================================
        // FULL UPDATE
        // =====================================================

        voucher.VoucherName =
            dto.VoucherName;

        voucher.VoucherCode =
            dto.VoucherCode;

        voucher.Description =
            dto.Description;

        voucher.StartedAt =
            dto.StartedAt;

        voucher.EndedAt =
            dto.EndedAt;

        voucher.ValidTimeDays =
            dto.ValidTimeDays;

        voucher.IsActive =
            dto.IsActive;

        await _unitOfWork
            .SaveChangesAsync();

        return _mapper.Map<VoucherResponseDto>(
            voucher);
    }

    // =========================================================
    // DELETE
    // =========================================================

    public async Task DeleteVoucher(int id)
    {
        ValidateId(id);

        var voucher =
            await _voucherRepository
                .GetVoucherByIdAsync(id);

        if (voucher == null)
        {
            throw new NotFoundException(
                "Không tìm thấy voucher.");
        }

        if (voucher.UsedCount > 0)
        {
            throw new BadRequestException(
                "Voucher đã được sử dụng, không thể xóa.");
        }

        var assignedCount =
            voucher.UserVouchers.Count;

        if (assignedCount > 0)
        {
            throw new BadRequestException(
                "Voucher đã được cấp cho user, không thể xóa.");
        }

        await _voucherRepository
            .DeleteByIdAsync(id);

        await _unitOfWork
            .SaveChangesAsync();
    }

    // =========================================================
    // ASSIGN
    // =========================================================

    public async Task AssignVoucherToUser(
        int userId,
        int voucherId)
    {
        ValidateId(userId);

        ValidateId(voucherId);

        var user =
            await _userRepository
                .GetByIDAsync(userId);

        if (user == null)
        {
            throw new NotFoundException(
                "Không tìm thấy user.");
        }

        var voucher =
            await _voucherRepository
                .GetVoucherByIdAsync(voucherId);

        if (voucher == null)
        {
            throw new NotFoundException(
                "Không tìm thấy voucher.");
        }

        if (!voucher.IsActive)
        {
            throw new BadRequestException(
                "Voucher đang bị vô hiệu hóa.");
        }

        var now = DateTime.UtcNow;

        if (now < voucher.StartedAt)
        {
            throw new BadRequestException(
                "Voucher chưa bắt đầu có hiệu lực.");
        }

        if (voucher.EndedAt.HasValue &&
            now >= voucher.EndedAt.Value)
        {
            throw new BadRequestException(
                "Voucher đã hết hạn.");
        }

        var existing =
            await _userVoucherRepository
                .GetByUserIdAndVoucherIdAsync(
                    userId,
                    voucherId);

        if (existing != null)
        {
            throw new BadRequestException(
                "User này đã được cấp voucher này.");
        }

        DateTime? expiredAt = null;

        if (voucher.EndedAt.HasValue)
        {
            expiredAt =
                voucher.EndedAt.Value;
        }
        else if (voucher.ValidTimeDays.HasValue)
        {
            expiredAt =
                now.Add(voucher.ValidTimeDays.Value);
        }

        var userVoucher =
            new UserVoucher
            {
                PromotionVoucherId =
                    voucher.PromotionVoucherId,

                UserId =
                    userId,

                IssuedAt =
                    now,

                ExpiredAt =
                    expiredAt,

                ValidationTimeDays =
                    voucher.ValidTimeDays,

                IsUsed = false
            };

        await _userVoucherRepository
            .AddAsync(userVoucher);

        await _unitOfWork
            .SaveChangesAsync();
    }

    // =========================================================
    // REMOVE
    // =========================================================

    public async Task RemoveVoucherFromUser(
        int userId,
        int voucherId)
    {
        ValidateId(userId);

        ValidateId(voucherId);

        var user =
            await _userRepository
                .GetByIDAsync(userId);

        if (user == null)
        {
            throw new NotFoundException(
                "Không tìm thấy user.");
        }

        var voucher =
            await _voucherRepository
                .GetVoucherByIdAsync(voucherId);

        if (voucher == null)
        {
            throw new NotFoundException(
                "Không tìm thấy voucher.");
        }

        var userVoucher =
            await _userVoucherRepository
                .GetByUserIdAndVoucherIdAsync(
                    userId,
                    voucherId);

        if (userVoucher == null)
        {
            throw new BadRequestException(
                "User này chưa được cấp voucher.");
        }

        if (userVoucher.IsUsed)
        {
            throw new BadRequestException(
                "Voucher đã được sử dụng, không thể thu hồi.");
        }

        await _userVoucherRepository
            .DeleteAsync(userVoucher);

        await _unitOfWork
            .SaveChangesAsync();
    }
    //lúc order
    public async Task UseVoucher(List<UserAppliedPromotionCache> Voucher)
    {

        var voucherIds = Voucher.Select(x => x.VoucherId).Where(x => x < 0).ToList();
        if (voucherIds.Any()) throw new BadRequestException("một hoặc một vài voucher có id là sô âm ko hợp lệ.");
        var vouchers = await _voucherRepository.GetVoucherByIdsAsync(voucherIds);
        vouchers.Select(x =>
        {
            if (x == null) throw new NotFoundException("ko tìm thấy voucher.");
            if (x.UsedCount >= x.UsageLimit) throw new BadRequestException("voucher đã hết lượt sử dụng.");
            ValidateVoucherAgainstPromotion(x.StartedAt, x.EndedAt, x.ValidTimeDays, x.Promotion);
            x.ReserveQuantity++;
        });

        await _unitOfWork.SaveChangesAsync();
    }

    public async Task ApplyVoucherToOrder(int voucherId)
    {
        var userId = _currentUser.UserId;
        ValidateId(voucherId);
        var voucher = await _voucherRepository.GetByIdAsync(voucherId);
        if(voucher ==null) throw new NotFoundException("Không tìm thấy voucher.");
        if (voucher.UsedCount >= voucher.UsageLimit) throw new BadRequestException("voucher đã hết lượt sử dụng.");
        var userVoucher = await _userVoucherRepository.GetByUserIdAndVoucherIdAsync(userId,voucherId);
        if(userVoucher == null) throw new NotFoundException("bạn hiện ko có voucher này.");
        await _checkoutService.ApplyVoucherToCheckout(voucherId);
        
    }
    
    // =========================================================
    // VALIDATION
    // =========================================================

    private static void ValidateCreateVoucher(
        CreateVoucherDto dto)
    {
        if (dto.PromotionId <= 0)
        {
            throw new BadRequestException(
                "PromotionId không hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(
                dto.VoucherName))
        {
            throw new BadRequestException(
                "Tên voucher không được để trống.");
        }

        if (string.IsNullOrWhiteSpace(
                dto.VoucherCode))
        {
            throw new BadRequestException(
                "Voucher code không được để trống.");
        }

        if (dto.StartedAt == default)
        {
            throw new BadRequestException(
                "StartedAt không hợp lệ.");
        }

        ValidateTime(
            dto.StartedAt,
            dto.EndedAt,
            dto.ValidTimeDays);
    }

    private static void ValidateUpdateVoucher(
        UpdateVoucherDto dto,
        PromotionVoucher voucher)
    {
        if (string.IsNullOrWhiteSpace(
                dto.VoucherName))
        {
            throw new BadRequestException(
                "Tên voucher không được để trống.");
        }

        if (string.IsNullOrWhiteSpace(
                dto.VoucherCode))
        {
            throw new BadRequestException(
                "Voucher code không được để trống.");
        }

        if (dto.StartedAt == default)
        {
            throw new BadRequestException(
                "StartedAt không hợp lệ.");
        }

        ValidateTime(
            dto.StartedAt,
            dto.EndedAt,
            dto.ValidTimeDays);
    }

    private static void ValidateTime(
        DateTime startedAt,
        DateTime? endedAt,
        TimeSpan? validTimeDays)
    {
        if (startedAt == default)
        {
            throw new BadRequestException(
                "StartedAt không hợp lệ.");
        }

        if (endedAt.HasValue &&
            startedAt >= endedAt.Value)
        {
            throw new BadRequestException(
                "StartedAt phải nhỏ hơn EndedAt.");
        }

        if (validTimeDays.HasValue &&
            validTimeDays.Value <= TimeSpan.Zero)
        {
            throw new BadRequestException(
                "ValidTimeDays phải lớn hơn 0.");
        }

        if (endedAt.HasValue &&
            validTimeDays.HasValue)
        {
            throw new BadRequestException(
                "Voucher không được đồng thời có EndedAt và ValidTimeDays.");
        }

        if (!endedAt.HasValue &&
            !validTimeDays.HasValue)
        {
            throw new BadRequestException(
                "Voucher phải có EndedAt hoặc ValidTimeDays.");
        }
    }

    private static void ValidateVoucherAgainstPromotion(
        DateTime startedAt,
        DateTime? endedAt,
        TimeSpan? validTimeDays,
        Promotion promotion)
    {
        if (startedAt < promotion.StartedAt)
        {
            throw new BadRequestException(
                "Voucher không được bắt đầu trước Promotion.");
        }

        // Promotion có thời hạn cố định
        if (promotion.EndedAt.HasValue)
        {
            if (!endedAt.HasValue)
            {
                throw new BadRequestException(
                    "Voucher thuộc promotion có thời hạn phải có EndedAt.");
            }

            if (endedAt.Value >
                promotion.EndedAt.Value)
            {
                throw new BadRequestException(
                    "Thời gian kết thúc của voucher không được vượt quá thời gian kết thúc của promotion.");
            }

            if (validTimeDays.HasValue)
            {
                throw new BadRequestException(
                    "Voucher thuộc promotion có thời hạn không được sử dụng ValidTimeDays.");
            }

            return;
        }

        // Promotion không có EndedAt
        if (!validTimeDays.HasValue)
        {
            throw new BadRequestException(
                "Promotion không có thời hạn nên voucher phải sử dụng ValidTimeDays.");
        }

        if (endedAt.HasValue)
        {
            throw new BadRequestException(
                "Promotion không có thời hạn nên voucher không được có EndedAt.");
        }
    }

    private static void ValidateQuery(
        QueryVoucherDto dto)
    {
        if (dto.CurrentPage < 1)
        {
            throw new BadRequestException(
                "CurrentPage phải lớn hơn hoặc bằng 1.");
        }

        if (dto.PageSize < 1 ||
            dto.PageSize > 100)
        {
            throw new BadRequestException(
                "PageSize phải nằm trong khoảng từ 1 đến 100.");
        }

        if (!string.IsNullOrWhiteSpace(dto.SortBy) &&
            !AllowedSortFields.Contains(
                dto.SortBy.Trim()))
        {
            throw new BadRequestException(
                $"SortBy '{dto.SortBy}' không được hỗ trợ.");
        }

        if (dto.FromDate.HasValue &&
            dto.ToDate.HasValue &&
            dto.FromDate.Value > dto.ToDate.Value)
        {
            throw new BadRequestException(
                "FromDate không được lớn hơn ToDate.");
        }
    }

    // =========================================================
    // NORMALIZE
    // =========================================================

    private static void NormalizeCreateDto(
        CreateVoucherDto dto)
    {
        dto.VoucherCode =
            dto.VoucherCode
                .Trim()
                .ToUpperInvariant();

        dto.VoucherName =
            dto.VoucherName.Trim();

        dto.Description =
            string.IsNullOrWhiteSpace(
                dto.Description)
                ? null
                : dto.Description.Trim();
    }

    private static void NormalizeUpdateDto(
        UpdateVoucherDto dto)
    {
        dto.VoucherCode =
            dto.VoucherCode
                .Trim()
                .ToUpperInvariant();

        dto.VoucherName =
            dto.VoucherName.Trim();

        dto.Description =
            string.IsNullOrWhiteSpace(
                dto.Description)
                ? null
                : dto.Description.Trim();
    }

    private static void NormalizeQuery(
        QueryVoucherDto dto)
    {
        if (!string.IsNullOrWhiteSpace(dto.Search))
        {
            dto.Search =
                dto.Search.Trim();
        }

        if (!string.IsNullOrWhiteSpace(dto.SortBy))
        {
            dto.SortBy =
                dto.SortBy.Trim();
        }
    }

    // =========================================================
    // HELPERS
    // =========================================================

    private static void ValidateId(int id)
    {
        if (id <= 0)
        {
            throw new BadRequestException(
                "Id không hợp lệ.");
        }
    }

    private async Task EnsureVoucherExists(
        int id)
    {
        var voucher =
            await _voucherRepository
                .GetByIDAsync(id);

        if (voucher == null)
        {
            throw new NotFoundException(
                "Không tìm thấy voucher.");
        }
    }

public async Task<List<VoucherChange>>
    CheckoutReconcile(
        List<VoucherReconcileInput> inputs)
{
    if (inputs.Count == 0)
    {
        return [];
    }

    var voucherIds =
        inputs
            .Select(x => x.PromotionVoucherId)
            .Distinct()
            .ToList();

    var vouchers =
        await _promotionVoucherRepository
            .GetForCheckoutReconcileAsync(
                voucherIds);

    var voucherDictionary =
        vouchers.ToDictionary(x => x.Id);

    var changes =
        new List<VoucherChange>();

    var now = DateTime.UtcNow;

    foreach (var input in inputs)
    {
        // =========================
        // NOT FOUND
        // =========================

        if (!voucherDictionary.TryGetValue(
                input.PromotionVoucherId,
                out var voucher))
        {
            changes.Add(new VoucherChange
            {
                Type =
                    VoucherChangeType.NotFound,

                PromotionVoucherId =
                    input.PromotionVoucherId,

                PromotionId =
                    input.PromotionId,

                Message =
                    "Voucher no longer exists."
            });

            continue;
        }

        // =========================
        // PROMOTION CHANGED
        // =========================

        if (voucher.PromotionId !=
            input.PromotionId)
        {
            changes.Add(new VoucherChange
            {
                Type =
                    VoucherChangeType.PromotionChanged,

                PromotionVoucherId =
                    voucher.Id,

                PromotionId =
                    voucher.PromotionId,

                OldValue =
                    input.PromotionId.ToString(),

                NewValue =
                    voucher.PromotionId.ToString(),

                Message =
                    "Voucher promotion has changed."
            });

            continue;
        }

        // =========================
        // INACTIVE
        // =========================

        if (!voucher.IsActive)
        {
            changes.Add(new VoucherChange
            {
                Type =
                    VoucherChangeType.Inactive,

                PromotionVoucherId =
                    voucher.Id,

                PromotionId =
                    voucher.PromotionId,

                OldValue =
                    "Active",

                NewValue =
                    "Inactive",

                Message =
                    "Voucher is inactive."
            });

            continue;
        }

        // =========================
        // PROMOTION INACTIVE
        // =========================

        if (!voucher.Promotion.IsActive)
        {
            changes.Add(new VoucherChange
            {
                Type =
                    VoucherChangeType.PromotionChanged,

                PromotionVoucherId =
                    voucher.Id,

                PromotionId =
                    voucher.PromotionId,

                OldValue =
                    "Active",

                NewValue =
                    "Inactive",

                Message =
                    "Voucher promotion is inactive."
            });

            continue;
        }

        // =========================
        // NOT STARTED
        // =========================

        if (voucher.StartedAt > now)
        {
            changes.Add(new VoucherChange
            {
                Type =
                    VoucherChangeType.NotStarted,

                PromotionVoucherId =
                    voucher.Id,

                PromotionId =
                    voucher.PromotionId,

                OldValue =
                    input.StartedAt.ToString("O"),

                NewValue =
                    voucher.StartedAt.ToString("O"),

                Message =
                    "Voucher has not started yet."
            });

            continue;
        }

        // =========================
        // EXPIRED
        // =========================

        if (IsExpired(voucher, now))
        {
            changes.Add(new VoucherChange
            {
                Type =
                    VoucherChangeType.Expired,

                PromotionVoucherId =
                    voucher.Id,

                PromotionId =
                    voucher.PromotionId,

                OldValue =
                    GetExpirationValue(input),

                NewValue =
                    GetExpirationValue(voucher),

                Message =
                    "Voucher has expired."
            });

            continue;
        }

        // =========================
        // USAGE LIMIT
        // =========================

        if (voucher.UsageLimit > 0 &&
            voucher.UsedCount +
                voucher.ReserveQuantity >=
                voucher.UsageLimit)
        {
            changes.Add(new VoucherChange
            {
                Type =
                    VoucherChangeType.UsageLimitReached,

                PromotionVoucherId =
                    voucher.Id,

                PromotionId =
                    voucher.PromotionId,

                OldValue =
                    $"{input.UsedCount + input.ReserveQuantity}/{input.UsageLimit}",

                NewValue =
                    $"{voucher.UsedCount + voucher.ReserveQuantity}/{voucher.UsageLimit}",

                Message =
                    "Voucher usage limit has been reached."
            });
        }
    }

    return changes;
}
private static bool IsExpired(
    PromotionVoucher voucher,
    DateTime now)
{
    if (voucher.EndedAt.HasValue &&
        voucher.EndedAt.Value < now)
    {
        return true;
    }

    if (voucher.ValidTimeDays.HasValue)
    {
        var validUntil =
            voucher.StartedAt +
            voucher.ValidTimeDays.Value;

        if (validUntil < now)
        {
            return true;
        }
    }

    return false;
}
private static string
    GetExpirationValue(
        PromotionVoucher voucher)
{
    if (voucher.EndedAt.HasValue)
    {
        return voucher.EndedAt
            .Value
            .ToString("O");
    }

    if (voucher.ValidTimeDays.HasValue)
    {
        return (
            voucher.StartedAt +
            voucher.ValidTimeDays.Value)
            .ToString("O");
    }

    return "Unlimited";
}
private static string
    GetExpirationValue(
        VoucherReconcileInput input)
{
    if (input.EndedAt.HasValue)
    {
        return input.EndedAt
            .Value
            .ToString("O");
    }

    if (input.ValidTimeDays.HasValue)
    {
        return (
            input.StartedAt +
            input.ValidTimeDays.Value)
            .ToString("O");
    }

    return "Unlimited";
}
}