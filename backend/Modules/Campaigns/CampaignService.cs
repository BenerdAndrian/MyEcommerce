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
    private readonly IImageDeletionJobService _imageDeletionJobs;

    private readonly ICampaignImageService _imageService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    public CampaignService(
       ICampaignRepository campaignRepository,
       ICampaignImageRepository campaignImageRepository,
       ICampaingPromotionRepository campaignPromotionRepository,
       IPromotionRepository promotionRepository,
       IImageDeletionJobService imageDeletionJobs,
       ICampaignImageService imageService,
       IUnitOfWork unitOfWork,
       IMapper mapper)
    {
        _campaignRepository = campaignRepository;
        _campaignImageRepository = campaignImageRepository;
        _campaignPromotionRepository = campaignPromotionRepository;
        _promotionRepository = promotionRepository;
        _imageDeletionJobs = imageDeletionJobs;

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
        // s15c: trước đây campaign không tồn tại trả 200 với body rỗng
        var campaign = await _campaignRepository.GetCampaignByIdAsync(id)
            ?? throw new NotFoundException("Không tìm thấy chiến dịch.");
        var detail = _mapper.Map<CampaignDetailResponseDto>(campaign);

        // s15s: trước đây ảnh đã upload không bao giờ được trả (ImageUrls luôn null)
        var images = (await _campaignImageRepository.GetByCampaignIdAsync(id))
            .OrderBy(x => x.UploadedAt).ThenBy(x => x.Id)
            .ToList();
        detail.Images = images
            .Select(x => new CampaignImageDto { ImageId = x.Id, ImageUrl = x.ImageUrl, Title = x.Title, Description = x.Description, UploadedAt = x.UploadedAt })
            .ToList();
        detail.ImageUrls = images.Select(x => x.ImageUrl).ToList();
        return detail;
    }

    // Tiêu đề / tóm tắt bắt buộc, kết thúc sau bắt đầu (s15c: trước đây nhận campaign rỗng hoặc kết thúc trước khi bắt đầu)
    private static void EnsureValid(string? title, string? summary, DateTime? startedAt, DateTime? endedAt)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new BadRequestException("Vui lòng nhập tiêu đề chiến dịch.");
        if (string.IsNullOrWhiteSpace(summary))
            throw new BadRequestException("Vui lòng nhập nội dung tóm tắt chiến dịch.");
        if (startedAt.HasValue && endedAt.HasValue && endedAt <= startedAt)
            throw new BadRequestException("Thời gian kết thúc phải sau thời gian bắt đầu.");
    }

    public async Task<CampaignResponseDto> CreateCampaign(
        CreateCampaignDto dto)
    {
        EnsureValid(dto.Title, dto.SummaryContent, dto.StartedAt, dto.EndedAt);
        var campaign = await _campaignRepository.GetCampaignNameAsync(dto.Title);
        if (campaign != null) throw new ConflictException("Đã có chiến dịch cùng tên.");
        var createCampaignDto = _mapper.Map<Campaign>(dto);
        // Mô tả tùy chọn ở API nhưng cột NOT NULL (s15c: thiếu mô tả → 500)
        createCampaignDto.Description ??= string.Empty;
        // Mapping bỏ qua CreatedAt (BaseEntity không tự gán) → trước đây mọi campaign có ngày tạo 0001-01-01
        createCampaignDto.CreatedAt = DateTime.UtcNow;
        await _campaignRepository.AddAsync(createCampaignDto);
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<CampaignResponseDto>(createCampaignDto);
    }

    public async Task<CampaignResponseDto> UpdateCampaign(
        int id,
        UpdateCampaignDto dto)
    {
        var campaign = await _campaignRepository.GetByIdAsync(id);
        if (campaign == null) throw new NotFoundException("Không tìm thấy chiến dịch.");
        // Tiêu đề / tóm tắt trống = giữ giá trị cũ (PATCH), ngày luôn ghi theo request
        EnsureValid(string.IsNullOrEmpty(dto.Title) ? campaign.Title : dto.Title,
            string.IsNullOrEmpty(dto.SummaryContent) ? campaign.SummaryContent : dto.SummaryContent,
            dto.StartedAt, dto.EndedAt);
        var campaignTitle = string.IsNullOrEmpty(dto.Title) ? null : await _campaignRepository.GetCampaignNameAsync(dto.Title);
        if (campaignTitle != null && campaignTitle.Id != id) throw new ConflictException("Đã có chiến dịch khác cùng tên.");
        if (!string.IsNullOrEmpty(dto.Title)) campaign.Title = dto.Title;
        if (!string.IsNullOrEmpty(dto.SummaryContent)) campaign.SummaryContent = dto.SummaryContent;
        // null = giữ mô tả cũ (s15c: trước đây ghi null vào cột NOT NULL → 500)
        if (dto.Description != null) campaign.Description = dto.Description;
        campaign.StartedAt = dto.StartedAt;
        campaign.EndedAt = dto.EndedAt;
        campaign.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<CampaignResponseDto>(campaign);
    }

    public async Task DeleteCampaign(int id)
    {
        var campaign = await _campaignRepository.GetByIdAsync(id);
        if (campaign == null) throw new NotFoundException("Không tìm thấy chiến dịch.");

        // s15c: quan hệ ảnh / promotion là ClientCascade (DB không cascade) nên trước đây campaign có ảnh hoặc promotion
        // luôn 409, và ảnh Cloudinary không được xóa. Nay: gỡ liên kết promotion (promotion giữ nguyên), xóa ảnh + đưa
        // PublicId vào outbox xóa ảnh, xóa campaign — một transaction.
        var images = await _campaignImageRepository.GetByCampaignIdAsync(id);
        var links = await _campaignPromotionRepository.GetAllPromotionByCampaignId(id);

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            foreach (var link in links)
                await _campaignPromotionRepository.DeleteByIdAsync(link.Id);
            await _campaignImageRepository.DeleteAllImageByCampaignIdAsync(id);
            foreach (var image in images.Where(x => !string.IsNullOrWhiteSpace(x.PublicId)))
                await _imageDeletionJobs.EnqueueDeletionAsync(image.PublicId);
            await _campaignRepository.DeleteCampaignByIdAsync(id);

            await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Campaign đang được sử dụng, không thể xóa.");
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    public async Task ActivateCampaign(int id)
    {
        var campaign = await _campaignRepository.GetByIdAsync(id);
        if (campaign == null) throw new NotFoundException("Không tìm thấy chiến dịch.");
        if (campaign.IsActive) throw new BadRequestException("chiến dịch đang được kích hoạt");
        campaign.IsActive = true;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeactivateCampaign(int id)
    {
        var campaign = await _campaignRepository.GetByIdAsync(id);
        if (campaign == null) throw new NotFoundException("Không tìm thấy chiến dịch.");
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
        if (campaign == null) throw new NotFoundException("Không tìm thấy chiến dịch.");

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
        if (campaign == null) throw new NotFoundException("Không tìm thấy chiến dịch.");
        var campaignImage = await _campaignImageRepository.GetCampaignImageByIdAsync(imageId);
        if (campaignImage == null) throw new NotFoundException("Không tìm thấy hình ảnh chiến dịch");
        if (campaignImage.CampaignId != id) throw new BadRequestException("hình ảnh này không thuộc chiến dịch này.");
        await _imageService.DeleteCampaignImageAsync(imageId);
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