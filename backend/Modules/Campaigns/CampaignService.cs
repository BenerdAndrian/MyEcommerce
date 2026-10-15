using AutoMapper;
using es;
using es.Services;
using Features.Marketing.Campaigns.Contracts;

public class CampaignService : ICampaignService
{
    private readonly ICampaignRepository _campaignRepository;
    private readonly ICampaignImageRepository _campaignImageRepository;
    private readonly ICampaingPromotionRepository _campaignPromotionRepository;
    private readonly IPromotionRepository _promotionRepository;
    private readonly IImageDeletionJobRepository _imageDeletionJobRepository;

    private readonly ICampaignImageService _imageService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    public CampaignService(
       ICampaignRepository campaignRepository,
       ICampaignImageRepository campaignImageRepository,
       ICampaingPromotionRepository campaignPromotionRepository,
       IPromotionRepository promotionRepository,
       IImageDeletionJobRepository imageDeletionJobRepository,
       ICampaignImageService imageService,
       IUnitOfWork unitOfWork,
       IMapper mapper)
    {
        _campaignRepository = campaignRepository;
        _campaignImageRepository = campaignImageRepository;
        _campaignPromotionRepository = campaignPromotionRepository;
        _promotionRepository = promotionRepository;
        _imageDeletionJobRepository = imageDeletionJobRepository;

        _imageService = imageService;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<PagedResult<CampaignResponseDto>> GetAllCampaigns(QueryCampaignDto dto)
    {
        var campaigns = await _campaignRepository.GetAllCampaignsAsync(dto);
        return campaigns;
    }

    public async Task<CampaignDetailResponseDto> GetCampaignById(int id)
    {
        var campaign = await _campaignRepository.GetCampaignByIdAsync(id);
        return _mapper.Map<CampaignDetailResponseDto>(campaign);
    }

    public async Task<CampaignResponseDto> CreateCampaign(
        CreateCampaignDto dto)
    {
        var campaign = await _campaignRepository.GetCampaignNameAsync(dto.Title);
        if (campaign != null) throw new BadRequestException("đã có campaign cùng tên.");
        var createCampaignDto = _mapper.Map<Campaign>(dto);
        await _campaignRepository.AddAsync(createCampaignDto);
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<CampaignResponseDto>(createCampaignDto);
    }

    public async Task<CampaignResponseDto> UpdateCampaign(
        int id,
        UpdateCampaignDto dto)
    {
        var campaign = await _campaignRepository.GetByIdAsync(id);
        if (campaign == null) throw new NotFoundException("không tìm thấy campaign.");
        var campaignTitle = await _campaignRepository.GetCampaignNameAsync(dto.Title);
        if (campaignTitle != null && campaignTitle.Id != id) throw new BadRequestException("hiện đang có campaign khác bị trùng tên.");
        if (!string.IsNullOrEmpty(dto.Title)) campaign.Title = dto.Title;
        if (!string.IsNullOrEmpty(dto.SummaryContent)) campaign.SummaryContent = dto.SummaryContent;
        campaign.Description = dto.Description;
        campaign.StartedAt = dto.StartedAt;
        campaign.EndedAt = dto.EndedAt;

        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<CampaignResponseDto>(campaign);
    }

    public async Task DeleteCampaign(int id)
    {
        var campaign = await _campaignRepository.GetByIdAsync(id);
        if (campaign == null) throw new NotFoundException("không tìm thấy campaign.");
        await _campaignRepository.DeleteCampaignByIdAsync(id);
        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Campaign đang được sử dụng, không thể xóa.");
    }

    public async Task ActivateCampaign(int id)
    {
        var campaign = await _campaignRepository.GetByIdAsync(id);
        if (campaign == null) throw new NotFoundException("không tìm thấy campaign.");
        if (campaign.IsActive) throw new BadRequestException("chiến dịch đang được kích hoạt");
        campaign.IsActive = true;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeactivateCampaign(int id)
    {
        var campaign = await _campaignRepository.GetByIdAsync(id);
        if (campaign == null) throw new NotFoundException("không tìm thấy campaign.");
        if (!campaign.IsActive) throw new BadRequestException("chiến dịch đang chưa được kích hoạt");
        campaign.IsActive = false;
        await _unitOfWork.SaveChangesAsync();
    }


    // Campaign Image
    public async Task<UploadImagesResponseDto> AddCampaignImage(
        int id,
        AddCampaignImageDto dto)
    {
        var campaign = await _campaignRepository.GetByIdAsync(id);
        if (campaign == null) throw new NotFoundException("không tìm thấy campaign.");

        var result = await _imageService.UploadCampaignImageAsync(id, dto, "Campaign");

        // 1 ảnh: upload thất bại thì báo lỗi (trước đây vẫn trả 200 dù không lưu gì)
        if (result.Uploaded.Count == 0)
        {
            throw new BadRequestException(
                "Không tải được ảnh lên: " + string.Join("; ", result.Failed.Select(x => x.Message)));
        }

        return result;
    }

    public async Task DeleteCampaignImage(
        int id,
        int imageId)
    {
        var campaign = await _campaignRepository.GetByIdAsync(id);
        if (campaign == null) throw new NotFoundException("không tìm thấy campaign.");
        var campaignImage = await _campaignImageRepository.GetCampaignImageByIdAsync(imageId);
        if (campaignImage == null) throw new NotFoundException("Không tìm thấy hình ảnh chiến dịch");
        if (campaignImage.CampaignId != id) throw new BadRequestException("hình ảnh này không thuộc chiến dịch này.");
        await _imageService.DeleteCampaignImageAsync(imageId);
    }

    public async Task UpdateCampaignImage(int imageId, UpdateCampaignImageDto dto)
    {
        var campaignImage = await _campaignImageRepository.GetCampaignImageByIdAsync(imageId);
        if (campaignImage == null) throw new NotFoundException("Không tìm thấy hình ảnh chiến dịch");

    }

    // Campaign Promotion
    public async Task<IEnumerable<PromotionResponseDto>> GetCampaignPromotions(
        int id)
    {
        var campaignPromotions = await _campaignPromotionRepository.GetAllPromotionByCampaignId(id);
        if (campaignPromotions == null || !campaignPromotions.Any()) return [];
        var promotionIds = campaignPromotions.Select(x => x.PromotionId).ToList();
        var promotions = await _promotionRepository.GetByIdsAsync(promotionIds);
        return _mapper.Map<List<PromotionResponseDto>>(promotions);
    }

    public async Task AddPromotionToCampaign(
 int campaignId,
 int promotionId)
    {
        var campaign =
            await _campaignRepository.GetCampaignByIdAsync(campaignId);

        if (campaign == null)
            throw new NotFoundException(
                "Không tìm thấy thông tin chiến dịch.");

        var promotion =
            await _promotionRepository.GetByIdAsync(promotionId);

        if (promotion == null)
            throw new NotFoundException(
                "Không tìm thấy thông tin promotion.");

        if (!promotion.IsActive)
            throw new BadRequestException(
                "Promotion này đang bị vô hiệu hóa.");

        var campaignPromotionIds =
            campaign.CampaignPromotions
                .Select(x => x.PromotionId)
                .ToList();

        if (campaignPromotionIds.Contains(promotionId))
            throw new BadRequestException(
                "Promotion này hiện đã được thêm vào campaign rồi.");

        var campaignPromotion = new CampaignPromotion
        {
            CampaignId = campaignId,
            PromotionId = promotionId
        };

        await _campaignPromotionRepository.AddAsync(campaignPromotion);

        await _unitOfWork.SaveChangesAsync();
    }

    // Theo route {campaignId}/promotions/{promotionId}
    public async Task RemovePromotionFromCampaign(
        int campaignId,
        int promotionId)
    {
        var campaignPromotion =
            (await _campaignPromotionRepository
                .GetAllPromotionByCampaignId(campaignId))
            .FirstOrDefault(x => x.PromotionId == promotionId);

        if (campaignPromotion == null) throw new NotFoundException("Không tìm thấy campaign promotion.");

        await _campaignPromotionRepository.DeleteByIdAsync(campaignPromotion.Id);

        await _unitOfWork.SaveChangesAsync();
    }
}