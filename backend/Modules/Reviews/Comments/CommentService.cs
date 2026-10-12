using AutoMapper;
using es;
using Infrastructure.Storage.Contracts;

public class CommentService : ICommentService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IUserRepository _userRepository;
    private readonly ICommentLikeRepository _commentLikeRepository;
    private readonly IImageService _imageService;
    private readonly IProductRepository _productRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly ICloudStorageService _cloudStorageService;
    private readonly ICommentImageRepository _commentImageRepository;
    private readonly IMapper _mapper;
    private readonly ICommentRepository _commentRepository;
    private readonly IImageDeletionQueue _imageDeletionQueue;
    public CommentService(
    IUnitOfWork unitOfWork,
    IUserRepository userRepository,
    ICommentLikeRepository commentLikeRepository,
    IImageService imageService,
    IProductRepository productRepository,
    ICurrentUserService currentUserService,
    ICommentImageRepository commentImageRepository,
    IMapper mapper,
    ICommentRepository commentRepository,
    IImageDeletionQueue imageDeletionQueue)
    {
        _unitOfWork = unitOfWork;
        _userRepository = userRepository;
        _commentLikeRepository = commentLikeRepository;
        _imageService = imageService;
        _productRepository = productRepository;
        _currentUserService = currentUserService;
        _commentImageRepository = commentImageRepository;
        _mapper = mapper;
        _commentRepository = commentRepository;
        _imageDeletionQueue = imageDeletionQueue;
    }

    public async Task<IEnumerable<CommentResponseDto>> GetAllComments()
    {
        var comments = await _commentRepository.GetAllCommentsAsync();
        var result = new List<CommentResponseDto>();
        comments.ForEach(x =>
        {
            result.Add(new CommentResponseDto
            {
                CommentId = x.CommentId,
                ProductId = x.ProductId,
                ProductName = x.Product.ProductName,
                UserName = x.User.UserName,
                content = x.Content,
                LikeCount = x.LikeCount,
                ImageCount = x.CommentImages.Count,
                CreatedAt = x.CreatedAt,
                UpdatedAt = x.UpdatedAt
            });
        });

        return result;
    }

    public async Task<IEnumerable<CommentResponseDto>> GetCommentsByProductId(
        int productId)
    {
        var comments = await _commentRepository.GetCommentsByProductId(productId);
        var result = comments.Select(x =>

            new CommentResponseDto
            {
                CommentId = x.CommentId,
                ProductId = x.ProductId,
                ProductName = x.Product.ProductName,
                UserName = x.User.UserName,
                content = x.Content,
                LikeCount = x.LikeCount,
                ImageCount = x.CommentImages.Count,
                CreatedAt = x.CreatedAt,
                UpdatedAt = x.UpdatedAt
            }
        ).ToList();

        return result;
    }

    public async Task<IEnumerable<CommentResponseDto>> GetCommentsByUserId(
        int userId)
    {
        var comments = await _commentRepository.GetCommentsByUserId(userId);
        var result = comments.Select(x => new CommentResponseDto
        {
            CommentId = x.CommentId,
            ProductId = x.ProductId,
            ProductName = x.Product.ProductName,
            UserName = x.User.UserName,
            content = x.Content,
            LikeCount = x.LikeCount,
            ImageCount = x.CommentImages.Count,
            CreatedAt = x.CreatedAt,
            UpdatedAt = x.UpdatedAt
        });
        return result;
    }

    public async Task<CommentDetailsResponseDto> GetCommentById(
        int commentId)
    {
        var comment = await _commentRepository.GetCommentById(commentId);
        if (comment == null) throw new NotFoundException("không tìm thấy comment.");
        var commentImages = comment.CommentImages;
        if (commentImages.Count != comment.CommentImages.Count) throw new BadRequestException("dữ liệu số lượng hình ảnh không khớp nhau.");
        var images = commentImages.Select(x => x.ImageUrl).ToList();
        return new CommentDetailsResponseDto
        {
            ProductId = comment.ProductId,
            ProductName = comment.Product.ProductName,
            UserName = comment.User.UserName,
            content = comment.Content,
            LikeCount = comment.LikeCount,
            ImageCount = comment.CommentImages.Count,
            CreatedAt = comment.CreatedAt,
            UpdatedAt = comment.UpdatedAt,
            Images = images
        };
    }


    // =========================================================
    // POST
    // =========================================================

    public async Task CreateComment(
        int productId,
        CreateCommentDto dto)
    {
        var product = await _productRepository.GetByIDAsync(productId);
        var userId = _currentUserService.UserId;
        if (product == null) throw new NotFoundException("Không tìm thấy sản phẩm này.");
        var images = dto.Images;
        var comment = new Comment
        {
            Content = dto.Content,
            ProductId = productId,
            UserId = userId,
            CreatedAt = DateTime.UtcNow,
        };

        await _commentRepository.AddAsync(comment);
        await _unitOfWork.SaveChangesAsync();
        if (dto.Images != null && dto.Images.Any())
            await _imageService.UploadCommentImagesAsync(comment.CommentId, images,"CommentImages");
    }


    // =========================================================
    // PATCH
    // =========================================================

    public async Task UpdateComment(
        int commentId,
        UpdateCommentDto dto)
    {
        var comment = await _commentRepository.GetByIDAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        comment.Content = dto.Content;
        comment.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();
    }
    
     public async Task AddCommentImages(
        int commentId,
        AddCommentImagesDto dto)
    {
        var comment = await _commentRepository.GetByIDAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        if(dto.Images != null && dto.Images.Any())
        {
            await _imageService.UploadCommentImagesAsync(commentId,dto.Images,"CommentImages");
        }
        comment.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();
    }

     public async Task DeleteCommentImages(
       int commentImageId)
    {
        var commentImage = await _commentImageRepository.GetByIDAsync(commentImageId);
        if (commentImage == null) throw new NotFoundException("Không tìm thấy commentImage.");
        var comment = await _commentRepository.GetByIDAsync(commentImage.CommentId);
        if(comment == null) throw new NotFoundException("Không tìm thấy thông tin comment này.");
        var publicId = commentImage.PublicId;
        await _commentImageRepository.DeleteByIdAsync(commentImageId);
        comment.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();
        //background service
        await _imageDeletionQueue.EnqueueAsync(new ImageDeletionJob
        {
            PublicId = publicId,
            CreatedAt = DateTime.UtcNow,
            RetryCount=3,
        });
    }

    public async Task ActivateComment(
        int commentId)
    {
        var comment = await _commentRepository.GetByIDAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        if (comment.IsActive) throw new BadRequestException("comment đang ở trạng thái active.");
        comment.IsActive = true;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeactivateComment(
        int commentId)
    {
        var comment = await _commentRepository.GetByIDAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        if (!comment.IsActive) throw new BadRequestException("comment đang ở trạng thái DeActive.");
        comment.IsActive = false;
        await _unitOfWork.SaveChangesAsync();
    }


    // =========================================================
    // DELETE
    // =========================================================

    public async Task DeleteComment(
        int commentId)
    {
        var comment = await _commentRepository.GetByIDAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        await _commentRepository.DeleteByIdAsync(commentId);
        await _unitOfWork.SaveChangesAsync();
    }


    // =========================================================
    // LIKE
    // =========================================================

    public async Task LikeComment(
        int commentId)
    {
        var comment = await _commentRepository.GetByIDAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        var userId = _currentUserService.UserId;
        var commentLike = await _commentLikeRepository.GetCommentLikeByUserAndCommentId(commentId, userId);
        if (commentLike != null) throw new BadRequestException("Bạn đã thích comment này.");
        var like = new CommentLike
        {
            UserId = userId,
            CommentId = comment.CommentId
        };
        await _commentLikeRepository.AddAsync(like);
        comment.LikeCount++;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task UnlikeComment(
        int commentId)
    {
        var comment = await _commentRepository.GetByIDAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        var userId = _currentUserService.UserId;
        var commentLike = await _commentLikeRepository.GetCommentLikeByUserAndCommentId(commentId, userId);
        if (commentLike == null) throw new BadRequestException("Bạn chưa thích comment này.");
        
        if(comment.LikeCount > 0) comment.LikeCount--;
        await _commentLikeRepository.DeleteByIdAsync(commentLike.CommentLikeId);
       
        await _unitOfWork.SaveChangesAsync();
    }
}