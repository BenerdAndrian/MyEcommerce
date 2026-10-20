using AutoMapper;
using es;

public class RankService : IRankService
{
    private readonly IRankRepository _rankRepository;
    private readonly IUserRankRepository _userRankRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly IBaseRepository<PromotionRule> _promotionRuleRepository;
    private readonly ICurrentUserService _currentUserService;

    public RankService(
        IRankRepository rankRepository,
        IUserRankRepository userRankRepository,
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper,
        IBaseRepository<PromotionRule> promotionRuleRepository,
        ICurrentUserService currentUserService)
    {
        _currentUserService = currentUserService;
        _promotionRuleRepository = promotionRuleRepository;
        _rankRepository = rankRepository;
        _userRankRepository = userRankRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<IEnumerable<RankResponseDto>> GetAllRanks()
    {
        var ranks = await _rankRepository.GetAllRanksAsync();

        return _mapper.Map<List<RankResponseDto>>(ranks);
    }

    public async Task<RankResponseDto> GetRankById(int id)
    {
        var rank = await _rankRepository.GetRankByIdAsync(id);

        if (rank == null)
            throw new NotFoundException(
                "Không tìm thấy rank.");

        return _mapper.Map<RankResponseDto>(rank);
    }

    public async Task<IEnumerable<UserResponseDto>> GetUsersByRankId(
        int id)
    {
        var rank = await _rankRepository.GetRankByIdAsync(id);

        if (rank == null)
            throw new NotFoundException(
                "Không tìm thấy rank.");

        var users =
            await _userRankRepository.GetUsersByRankIdAsync(id);

        return _mapper.Map<List<UserResponseDto>>(users);
    }

    public async Task<RankResponseDto> CreateRank(
        CreateRankDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.RankName))
            throw new BadRequestException(
                "Tên rank không được để trống.");

        if (dto.RequiredPoints < 0)
            throw new BadRequestException(
                "RequiredPoints không được nhỏ hơn 0.");

        if (dto.ExpirationDays.HasValue &&
            dto.ExpirationDays.Value <= 0)
        {
            throw new BadRequestException(
                "ExpirationDays phải lớn hơn 0.");
        }

        var existingRank =
            await _rankRepository.GetByNameAsync(dto.RankName);

        if (existingRank != null)
            throw new BadRequestException(
                "Tên rank đã tồn tại.");

        var rank = _mapper.Map<Rank>(dto);

        rank.IsActive = true;

        await _rankRepository.AddAsync(rank);

        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<RankResponseDto>(rank);
    }

    public async Task<RankResponseDto> UpdateRank(
        int id,
        UpdateRankDto dto)
    {
        var rank =
            await _rankRepository.GetRankByIdAsync(id);

        if (rank == null)
            throw new NotFoundException(
                "Không tìm thấy rank.");

        if (string.IsNullOrWhiteSpace(dto.RankName))
            throw new BadRequestException(
                "Tên rank không được để trống.");

        if (dto.RequiredPoints < 0)
            throw new BadRequestException(
                "RequiredPoints không được nhỏ hơn 0.");

        if (dto.ExpirationDays.HasValue &&
            dto.ExpirationDays.Value <= 0)
        {
            throw new BadRequestException(
                "ExpirationDays phải lớn hơn 0.");
        }

        var duplicateRank = await _rankRepository.IsDuplicatedRank(id,dto.RankName);
        
        if (duplicateRank)
            throw new BadRequestException(
                "Tên rank đã tồn tại.");

        rank.RankName = dto.RankName;
        rank.RequiredPoints = dto.RequiredPoints;
        rank.ExpirationDays = dto.ExpirationDays;

        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<RankResponseDto>(rank);
    }

    public async Task DeleteRank(int id)
    {
        var rank =
            await _rankRepository.GetRankByIdAsync(id);

        if (rank == null)
            throw new NotFoundException(
                "Không tìm thấy rank.");

        // Trước đây chỉ kiểm tra rồi không xóa gì (API trả 204). Rank đã gán cho user là lịch sử hạng
        // (UserRanks) → không xóa, vô hiệu hóa thay thế.
        if (await _userRankRepository.AnyForRankAsync(id))
        {
            throw new ConflictException(
                "Rank đã được gán cho người dùng, không thể xóa. Hãy vô hiệu hóa rank thay vì xóa.");
        }

        // Rule UserRank của promotion lưu id rank dạng chuỗi (không có khóa ngoại)
        var idText = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var usedByPromotion = await _promotionRuleRepository.GetAllAsync(q => q
            .Where(x => x.PromotionRuleType == PromotionRuleType.UserRank && x.Value == idText)
            .Take(1));

        if (usedByPromotion.Count > 0)
        {
            throw new ConflictException(
                "Rank đang được dùng trong điều kiện khuyến mãi, không thể xóa.");
        }

        await _rankRepository.DeleteByIdAsync(rank.Id);
        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Rank đang được sử dụng, không thể xóa.");
    }

    public async Task ActivateRank(int id)
    {
        var rank =
            await _rankRepository.GetRankByIdAsync(id);

        if (rank == null)
            throw new NotFoundException(
                "Không tìm thấy rank.");

        if (rank.IsActive)
            throw new BadRequestException(
                "Rank đang được kích hoạt.");

        rank.IsActive = true;

        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeactivateRank(int id)
    {
        var rank =
            await _rankRepository.GetRankByIdAsync(id);

        if (rank == null)
            throw new NotFoundException(
                "Không tìm thấy rank.");

        if (!rank.IsActive)
            throw new BadRequestException(
                "Rank đang bị vô hiệu hóa.");

        rank.IsActive = false;

        await _unitOfWork.SaveChangesAsync();
    }

    public async Task<IEnumerable<UserRankResponseDto>>
        GetAllUserRanks()
    {
        var userRanks =
            await _userRankRepository
                .GetAllUserRanksAsync();

        return _mapper.Map<List<UserRankResponseDto>>(
            userRanks);
    }

    public async Task<RankResponseDto> GetCurrentUserRank(
        int userId)
    {
        var user =
            await _userRepository.GetByIdAsync(userId);

        if (user == null)
            throw new NotFoundException(
                "Không tìm thấy user.");

        var userRank =
            await _userRankRepository
                .GetCurrentUserRankAsync(userId);

        if (userRank == null)
            throw new NotFoundException(
                "User hiện chưa có rank.");

        return _mapper.Map<RankResponseDto>(
            userRank.Rank);
    }

    public async Task<IEnumerable<UserRankResponseDto>>
        GetUserRankHistory(int userId)
    {
        if (userId != _currentUserService.UserId && !_currentUserService.IsInRole("Admin"))
            throw new NotFoundException("Không tìm thấy user.");

        var user =
            await _userRepository.GetByIdAsync(userId);

        if (user == null)
            throw new NotFoundException(
                "Không tìm thấy user.");

        var history =
            await _userRankRepository
                .GetUserRankHistoryAsync(userId);

        return _mapper.Map<List<UserRankResponseDto>>(
            history);
    }
}