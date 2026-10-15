using AutoMapper;
using es;
using Features.Comments.Contracts;

public class CommentService : ICommentService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IUserRepository _userRepository;
    private readonly ICommentLikeRepository _commentLikeRepository;
    private readonly ICommentImageService _imageService;
    private readonly IProductRepository _productRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly ICloudStorageService _cloudStorageService;
    private readonly ICommentImageRepository _commentImageRepository;
    private readonly IMapper _mapper;
    private readonly ICommentRepository _commentRepository;
    private readonly IImageDeletionJobService _imageDeletionJobService;
    private readonly IPurchaseVerifier _purchaseVerifier;
    public CommentService(
    IUnitOfWork unitOfWork,
    IUserRepository userRepository,
    ICommentLikeRepository commentLikeRepository,
    ICommentImageService imageService,
    IProductRepository productRepository,
    ICurrentUserService currentUserService,
    ICommentImageRepository commentImageRepository,
    IMapper mapper,
    ICommentRepository commentRepository,
    IPurchaseVerifier purchaseVerifier,
    IImageDeletionJobService imageDeletionJobService)
    {
        _unitOfWork = unitOfWork;
        _userRepository = userRepository;
        _commentLikeRepository = commentLikeRepository;
        _imageService = imageService;
        _productRepository = productRepository;
        _currentUserService = currentUserService;
        _commentImageRepository = commentImageRepository;
        _purchaseVerifier = purchaseVerifier;
        _mapper = mapper;
        _commentRepository = commentRepository;
        _imageDeletionJobService = imageDeletionJobService;
    }

    public async Task<IEnumerable<CommentResponseDto>> GetAllComments()
    {
        var comments = await _commentRepository.GetAllCommentsAsync();
        var result = new List<CommentResponseDto>();
        comments.ForEach(x =>
        {
            result.Add(new CommentResponseDto
            {
                CommentId = x.Id,
                ProductId = x.ProductId,
                ProductName = x.Product.ProductName,
                UserName = x.User.UserName,
                IsShopComment = x.IsShopComment,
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
                CommentId = x.Id,
                ProductId = x.ProductId,
                ProductName = x.Product.ProductName,
                UserName = x.User.UserName,
                IsShopComment = x.IsShopComment,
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
            CommentId = x.Id,
            ProductId = x.ProductId,
            ProductName = x.Product.ProductName,
            UserName = x.User.UserName,
                IsShopComment = x.IsShopComment,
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
        // Comment bị ẩn chỉ chủ comment và admin xem được
        if (comment == null ||
            (!comment.IsActive && comment.UserId != _currentUserService.UserId && !_currentUserService.IsInRole("Admin")))
            throw new NotFoundException("không tìm thấy comment.");
        var commentImages = comment.CommentImages;
        var images = commentImages.Select(x => x.ImageUrl).ToList();
        return new CommentDetailsResponseDto
        {
            CommentId = comment.Id,
            ProductId = comment.ProductId,
            ProductName = comment.Product.ProductName,
            UserName = comment.User.UserName,
            IsShopComment = comment.IsShopComment,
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

    public async Task<UploadImagesResponseDto> CreateComment(
        int productId,
        CreateCommentDto dto)
    {
        var product = await _productRepository.GetByIdAsync(productId);
        var userId = _currentUserService.UserId;
        if (product == null) throw new NotFoundException("Không tìm thấy sản phẩm này.");
        if (string.IsNullOrWhiteSpace(dto.Content)) throw new BadRequestException("Nội dung bình luận không được để trống.");
        // Admin = shop: bình luận với tư cách shop; khách: phải đã mua sản phẩm
        var isShop = _currentUserService.IsInRole("Admin");
        if (!isShop && !await _purchaseVerifier.HasPurchasedAsync(userId, productId))
            throw new BadRequestException("Bạn cần mua và hoàn tất đơn hàng có sản phẩm này để bình luận.");
        var images = dto.Images;
        var comment = new Comment
        {
            Content = dto.Content,
            ProductId = productId,
            UserId = userId,
            IsShopComment = isShop,
            CreatedAt = DateTime.UtcNow,
        };

        await _commentRepository.AddAsync(comment);
        await _unitOfWork.SaveChangesAsync();
        if (dto.Images != null && dto.Images.Any())
            return await _imageService.UploadCommentImagesAsync(comment.Id, images,"CommentImages");

        return new UploadImagesResponseDto();
    }


    // =========================================================
    // PATCH
    // =========================================================

    public async Task UpdateComment(
        int commentId,
        UpdateCommentDto dto)
    {
        var comment = await _commentRepository.GetByIdAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        EnsureOwner(comment);
        comment.Content = dto.Content;
        comment.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();

        // Ảnh gửi kèm khi sửa (form-data) trước s14 bị bỏ qua: thêm vào comment như POST Images/{id}
        if (dto.Images is { Count: > 0 })
            await _imageService.UploadCommentImagesAsync(commentId, dto.Images, "CommentImages");
    }
    
     public async Task<UploadImagesResponseDto> AddCommentImages(
        int commentId,
        AddCommentImagesDto dto)
    {
        var comment = await _commentRepository.GetByIdAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        EnsureOwner(comment);
        var result = new UploadImagesResponseDto();
        if(dto.Images != null && dto.Images.Any())
        {
            result = await _imageService.UploadCommentImagesAsync(commentId,dto.Images,"CommentImages");
        }
        comment.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();
        return result;
    }

     public async Task DeleteCommentImages(
       int commentImageId)
    {
        var commentImage = await _commentImageRepository.GetByIdAsync(commentImageId);
        if (commentImage == null) throw new NotFoundException("Không tìm thấy commentImage.");
        var comment = await _commentRepository.GetByIdAsync(commentImage.CommentId);
        if(comment == null) throw new NotFoundException("Không tìm thấy thông tin comment này.");
        EnsureOwner(comment);
        // Record ảnh + job xóa file trên cloud (outbox) trong cùng transaction
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            await _commentImageRepository.DeleteByIdAsync(commentImageId);
            comment.UpdatedAt = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(commentImage.PublicId))
                await _imageDeletionJobService.EnqueueDeletionAsync(commentImage.PublicId);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    public async Task ActivateComment(
        int commentId)
    {
        var comment = await _commentRepository.GetByIdAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        if (comment.IsActive) throw new BadRequestException("comment đang ở trạng thái active.");
        comment.IsActive = true;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeactivateComment(
        int commentId)
    {
        var comment = await _commentRepository.GetByIdAsync(commentId);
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
        var comment = await _commentRepository.GetByIdAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        // Chủ comment hoặc admin (kiểm duyệt) mới được xóa
        if (!_currentUserService.IsInRole("Admin"))
            EnsureOwner(comment);

        // Ảnh + lượt thích xóa cùng (FK không cascade ở DB; trước đây comment đã có like → 500).
        // Một transaction: record ảnh và job xóa file trên cloud (outbox) cùng thành công hoặc cùng rollback.
        var images = await _commentImageRepository.GetAllAsync(q => q.Where(x => x.CommentId == commentId));
        var likes = await _commentLikeRepository.GetAllAsync(q => q.Where(x => x.CommentId == commentId));

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            foreach (var like in likes)
                await _commentLikeRepository.DeleteByIdAsync(like.Id);

            foreach (var image in images)
            {
                await _commentImageRepository.DeleteByIdAsync(image.Id);
                if (!string.IsNullOrWhiteSpace(image.PublicId))
                    await _imageDeletionJobService.EnqueueDeletionAsync(image.PublicId);
            }

            await _commentRepository.DeleteByIdAsync(commentId);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }


    // =========================================================
    // LIKE
    // =========================================================

    public async Task LikeComment(
        int commentId)
    {
        var comment = await _commentRepository.GetByIdAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        var userId = _currentUserService.UserId;
        var commentLike = await _commentLikeRepository.GetCommentLikeByUserAndCommentId(commentId, userId);
        if (commentLike != null) throw new BadRequestException("Bạn đã thích comment này.");
        var like = new CommentLike
        {
            UserId = userId,
            CommentId = comment.Id
        };
        await _commentLikeRepository.AddAsync(like);
        comment.LikeCount++;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task UnlikeComment(
        int commentId)
    {
        var comment = await _commentRepository.GetByIdAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        var userId = _currentUserService.UserId;
        var commentLike = await _commentLikeRepository.GetCommentLikeByUserAndCommentId(commentId, userId);
        if (commentLike == null) throw new BadRequestException("Bạn chưa thích comment này.");
        
        if(comment.LikeCount > 0) comment.LikeCount--;
        await _commentLikeRepository.DeleteByIdAsync(commentLike.Id);
       
        await _unitOfWork.SaveChangesAsync();
    }

    // Chỉ chủ comment được sửa nội dung / ảnh (id lấy từ URL, không tin client)
    private void EnsureOwner(Comment comment)
    {
        if (comment.UserId != _currentUserService.UserId)
            throw new ForbiddenException("Bạn không có quyền thao tác comment của người khác.");
    }
}
