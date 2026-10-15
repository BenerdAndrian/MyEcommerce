using AutoMapper;
using es;

public class VoucherService : IVoucherService
{
    private readonly IVoucherRepository _voucherRepository;
    private readonly IPromotionRepository _promotionRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUserVoucherRepository _userVoucherRepository;
    private readonly IPromotionVoucherRepository _promotionVoucherRepository;
    private readonly ICurrentUserService _currentUserService;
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
        IPromotionVoucherRepository promotionVoucherRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _promotionVoucherRepository = promotionVoucherRepository;
        _currentUserService = currentUserService;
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

        // Cột NOT NULL, DTO cho phép bỏ trống (trước đây → 500)
        voucher.Description ??= string.Empty;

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
                dto.Description ?? string.Empty;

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

        // Cột NOT NULL: không mô tả = chuỗi rỗng (trước đây null → 500)
        voucher.Description =
            dto.Description ?? string.Empty;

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

        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Voucher đã có lịch sử sử dụng, không thể xóa. Hãy vô hiệu hóa voucher.");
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
                .GetByIdAsync(userId);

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
                    voucher.Id,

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
                .GetByIdAsync(userId);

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

        _userVoucherRepository
            .Delete(userVoucher);

        await _unitOfWork
            .SaveChangesAsync();
    }
    //lúc order: giữ chỗ (ReserveQuantity++) cho các voucher user áp dụng.
    //Không SaveChanges: chạy trong transaction tạo order của caller.
    public async Task UseVoucher(List<UserAppliedPromotionCache> appliedPromotions)
    {
        var voucherIds = appliedPromotions
            .Where(x => x.VoucherId.HasValue)
            .Select(x => x.VoucherId!.Value)
            .Distinct()
            .ToList();

        if (voucherIds.Count == 0)
            return;

        var vouchers = await _voucherRepository.GetVoucherByIdsAsync(voucherIds);

        if (vouchers.Count != voucherIds.Count)
            throw new NotFoundException("ko tìm thấy voucher.");

        foreach (var voucher in vouchers)
        {
            if (voucher.UsageLimit > 0 &&
                voucher.UsedCount + voucher.ReserveQuantity >= voucher.UsageLimit)
                throw new BadRequestException("voucher đã hết lượt sử dụng.");

            ValidateVoucherAgainstPromotion(voucher.StartedAt, voucher.EndedAt, voucher.ValidTimeDays, voucher.Promotion);

            voucher.ReserveQuantity++;
        }
    }

    //lúc đặt hàng: giữ chỗ voucher (ReserveQuantity++) và đánh dấu voucher của user đã dùng,
    //để cùng 1 voucher không áp được cho nhiều order. Không SaveChanges (transaction của caller).
    //order bị hủy: trả chỗ đã giữ (ReserveQuantity--) và trả lại voucher cho user.
    //Không SaveChanges: chạy trong transaction hủy order của caller.
    public async Task ReleaseVouchersAsync(List<int> voucherIds, int userId)
    {
        voucherIds = voucherIds.Distinct().ToList();

        if (voucherIds.Count == 0)
            return;

        var vouchers = await _voucherRepository.GetVoucherByIdsAsync(voucherIds);

        foreach (var voucher in vouchers)
        {
            voucher.ReserveQuantity = Math.Max(0, voucher.ReserveQuantity - 1);

            var userVoucher =
                await _userVoucherRepository.GetByUserIdAndVoucherIdAsync(userId, voucher.Id);

            if (userVoucher != null)
            {
                userVoucher.IsUsed = false;
                userVoucher.UsedAt = null;
            }
        }
    }

    // =========================================================
    // CHECKOUT
    // =========================================================

    // Điều kiện để user được dùng voucher (cùng rule với CheckoutReconcile)
    // + user phải được phát voucher và chưa dùng.
    private async Task ValidateVoucherForUserAsync(
        PromotionVoucher voucher,
        int userId)
    {
        var now = DateTime.UtcNow;

        if (!voucher.IsActive)
            throw new BadRequestException("Voucher đã bị vô hiệu hóa.");

        if (!voucher.Promotion.IsActive)
            throw new BadRequestException("Chương trình khuyến mãi của voucher đã bị vô hiệu hóa.");

        if (voucher.StartedAt > now)
            throw new BadRequestException("Voucher chưa đến thời gian sử dụng.");

        if (IsExpired(voucher, now))
            throw new BadRequestException("Voucher đã hết hạn.");

        if (voucher.UsageLimit > 0 &&
            voucher.UsedCount + voucher.ReserveQuantity >= voucher.UsageLimit)
            throw new BadRequestException("Voucher đã hết lượt sử dụng.");

        var userVoucher =
            await _userVoucherRepository
                .GetByUserIdAndVoucherIdAsync(userId, voucher.Id);

        if (userVoucher == null)
            throw new BadRequestException("Bạn không sở hữu voucher này.");

        if (userVoucher.IsUsed)
            throw new BadRequestException("Bạn đã sử dụng voucher này.");

        if (userVoucher.ExpiredAt.HasValue && userVoucher.ExpiredAt.Value < now)
            throw new BadRequestException("Voucher của bạn đã hết hạn.");
    }

    public async Task<bool> ValidateVoucherApplicationAsync(
        int voucherId,
        CheckoutSession session)
    {
        ValidateId(voucherId);

        if (session.UserAppliedPromotions?.Any(x => x.VoucherId == voucherId) == true)
            throw new BadRequestException("Voucher này đã được áp dụng cho đơn hàng.");

        var voucher =
            (await _promotionVoucherRepository
                .GetByVoucherIdsAsync([voucherId]))
            .FirstOrDefault();

        if (voucher == null)
            throw new NotFoundException("Không tìm thấy voucher.");

        await ValidateVoucherForUserAsync(voucher, _currentUserService.UserId);

        return true;
    }

    public Task<bool> ValidateVoucherRemoveAsync(
        int voucherId,
        CheckoutSession session)
    {
        var isApplied =
            session.UserAppliedPromotions?
                .Any(x => x.VoucherId == voucherId) == true;

        if (!isApplied)
            throw new BadRequestException("Voucher này chưa được áp dụng cho đơn hàng.");

        return Task.FromResult(true);
    }

    // Nạp lại các voucher đang áp dụng; voucher không còn hợp lệ sẽ bị loại khỏi checkout.
    public async Task<List<UserAppliedPromotionCache>> RecalculateCheckoutVouchersAsync(
        List<int> voucherIds,
        CheckoutSession session)
    {
        var vouchers =
            await _promotionVoucherRepository
                .GetByVoucherIdsAsync(voucherIds);

        var userId = _currentUserService.UserId;
        var result = new List<UserAppliedPromotionCache>();

        foreach (var voucher in vouchers)
        {
            try
            {
                await ValidateVoucherForUserAsync(voucher, userId);
            }
            catch (BadRequestException)
            {
                continue;
            }

            result.Add(PromotionSnapshotMapper.ToUserAppliedCache(voucher));
        }

        return result;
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

        if (dto.UsageLimit < 0)
        {
            throw new BadRequestException(
                "Số lượt dùng tối đa không được âm.");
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
                .GetByIdAsync(id);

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
        return input.StartedAt
            .AddDays(input.ValidTimeDays.Value)
            .ToString("O");
    }

    return "Unlimited";
}
}