using AutoMapper;
using es;

public class VoucherService : IVoucherService
{
    private readonly IVoucherRepository _voucherRepository;
    private readonly IPromotionRepository _promotionRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUserVoucherRepository _userVoucherRepository;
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
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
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

        PromotionCodeRules.EnsureAcceptsCodes(promotion);

        ValidateVoucherAgainstPromotion(
            dto.StartedAt,
            dto.EndedAt,
            dto.ValidTimeDays,
            promotion);

        if (await _voucherRepository
            .VoucherNameExistsAsync(dto.VoucherName))
        {
            throw new ConflictException(
                "Tên voucher đã tồn tại.");
        }

        if (await _voucherRepository
            .VoucherCodeExistsAsync(dto.VoucherCode))
        {
            throw new ConflictException(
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
            throw new ConflictException(
                "Tên voucher đã tồn tại.");
        }

        if (await _voucherRepository
            .VoucherCodeExistsAsync(
                dto.VoucherCode,
                id))
        {
            throw new ConflictException(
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

            ApplyClaimSettings(voucher, dto);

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

        ApplyClaimSettings(voucher, dto);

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

        // Tài khoản đã đóng (s15c) không nhận voucher
        if (user == null || AccountStatusRules.IsDeleted(user))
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

        // Một chỗ dựng dòng ví (cùng với khách tự lưu): VoucherClaimRules.Issue
        await _userVoucherRepository
            .AddAsync(VoucherClaimRules.Issue(voucher, userId, now));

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
    //Order đặt trước khi có PromotionUsageReservation bị hủy: trả chỗ đã giữ (ReserveQuantity--)
    //và trả lại voucher cho user.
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

    // GET api/vouchers/me: voucher của user hiện tại; usableOnly = chỉ cái áp được ngay
    public async Task<List<MyVoucherDto>> GetMyVouchersAsync(bool usableOnly)
    {
        var now = DateTime.UtcNow;
        var owned = await _userVoucherRepository.GetByUserIdWithVoucherAsync(_currentUserService.UserId);

        var result = owned.Select(x =>
        {
            var reason = VoucherUsabilityRules.GetUnusableReason(x.PromotionVoucher, x, now);
            return new MyVoucherDto
            {
                UserVoucherId = x.Id,
                VoucherId = x.PromotionVoucherId,
                VoucherCode = x.PromotionVoucher.VoucherCode,
                VoucherName = x.PromotionVoucher.VoucherName,
                Description = x.PromotionVoucher.Description ?? "",
                PromotionId = x.PromotionVoucher.PromotionId,
                PromotionName = x.PromotionVoucher.Promotion?.PromotionName,
                StartedAt = x.PromotionVoucher.StartedAt,
                EndedAt = x.PromotionVoucher.EndedAt,
                ExpiredAt = x.ExpiredAt,
                IssuedAt = x.IssuedAt,
                IsUsed = x.IsUsed,
                UsedAt = x.UsedAt,
                IsUsable = reason == null,
                UnusableReason = reason
            };
        });

        return (usableOnly ? result.Where(x => x.IsUsable) : result).ToList();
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
                "Chương trình khuyến mãi không hợp lệ.");
        }

        if (dto.UsageLimit < 0)
        {
            throw new BadRequestException(
                "Số lượt dùng tối đa không được âm.");
        }

        if (dto.ClaimLimit < 0)
        {
            throw new BadRequestException(
                "Số lượt lưu tối đa không được âm.");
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
                "Thời gian bắt đầu không hợp lệ.");
        }

        ValidateTime(
            dto.StartedAt,
            dto.EndedAt,
            dto.ValidTimeDays);
    }

    // Khách tự lưu: số lượt lưu tối đa không nhỏ hơn số khách đã lưu
    private static void ApplyClaimSettings(PromotionVoucher voucher, UpdateVoucherDto dto)
    {
        if (dto.ClaimLimit < 0 || (dto.ClaimLimit > 0 && dto.ClaimLimit < voucher.ClaimedCount))
            throw new BadRequestException(
                $"Số lượt lưu tối đa không được nhỏ hơn số khách đã lưu ({voucher.ClaimedCount}).");
        voucher.IsClaimable = dto.IsClaimable;
        voucher.ClaimLimit = dto.ClaimLimit;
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
                "Thời gian bắt đầu không hợp lệ.");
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
                "Thời gian bắt đầu không hợp lệ.");
        }

        if (endedAt.HasValue &&
            startedAt >= endedAt.Value)
        {
            throw new BadRequestException(
                "Thời gian bắt đầu phải trước thời gian kết thúc.");
        }

        if (validTimeDays.HasValue &&
            validTimeDays.Value <= TimeSpan.Zero)
        {
            throw new BadRequestException(
                "Số ngày hiệu lực sau khi cấp phải lớn hơn 0.");
        }

        if (endedAt.HasValue &&
            validTimeDays.HasValue)
        {
            throw new BadRequestException(
                "Voucher chỉ dùng một trong hai: ngày kết thúc hoặc số ngày hiệu lực sau khi cấp.");
        }

        if (!endedAt.HasValue &&
            !validTimeDays.HasValue)
        {
            throw new BadRequestException(
                "Voucher cần ngày kết thúc hoặc số ngày hiệu lực sau khi cấp.");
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
                "Voucher không được bắt đầu trước khuyến mãi.");
        }

        // Promotion có thời hạn cố định
        if (promotion.EndedAt.HasValue)
        {
            if (!endedAt.HasValue)
            {
                throw new BadRequestException(
                    "Khuyến mãi có ngày kết thúc nên voucher phải có ngày kết thúc.");
            }

            if (endedAt.Value >
                promotion.EndedAt.Value)
            {
                throw new BadRequestException(
                    "Voucher không được kết thúc sau khuyến mãi.");
            }

            if (validTimeDays.HasValue)
            {
                throw new BadRequestException(
                    "Khuyến mãi có ngày kết thúc nên voucher không dùng số ngày hiệu lực sau khi cấp.");
            }

            return;
        }

        // Promotion không có EndedAt
        if (!validTimeDays.HasValue)
        {
            throw new BadRequestException(
                "Khuyến mãi không giới hạn thời gian nên voucher cần số ngày hiệu lực sau khi cấp.");
        }

        if (endedAt.HasValue)
        {
            throw new BadRequestException(
                "Khuyến mãi không giới hạn thời gian nên voucher không đặt ngày kết thúc.");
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

private static bool IsExpired(
    PromotionVoucher voucher,
    DateTime now) => VoucherUsabilityRules.IsExpired(voucher, now);
}