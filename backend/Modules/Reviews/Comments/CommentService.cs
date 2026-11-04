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
    private readonly IDomainEventOutbox _domainEvents;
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
    IImageDeletionJobService imageDeletionJobService,
    IDomainEventOutbox domainEvents)
    {
        _domainEvents = domainEvents;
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

    // Admin (kiểm duyệt): mọi bình luận kể cả trả lời (ParentCommentId cho biết là trả lời của bình luận nào)
    public async Task<IEnumerable<CommentResponseDto>> GetAllComments()
    {
        var comments = await _commentRepository.GetAllCommentsAsync();
        return comments.Select(x => ToDto(x)).ToList();
    }

    // Công khai: bình luận gốc đang hiện, mỗi cái kèm trả lời đang hiện (cũ → mới)
    public async Task<IEnumerable<CommentResponseDto>> GetCommentsByProductId(
        int productId)
    {
        var comments = await _commentRepository.GetCommentsByProductId(productId);
        return comments.Select(x => ToDto(x, includeReplies: true)).ToList();
    }

    public async Task<IEnumerable<CommentResponseDto>> GetCommentsByUserId(
        int userId)
    {
        var comments = await _commentRepository.GetCommentsByUserId(userId);
        return comments.Select(x => ToDto(x)).ToList();
    }

    public async Task<CommentDetailsResponseDto> GetCommentById(
        int commentId)
    {
        var comment = await _commentRepository.GetCommentById(commentId);
        // Comment bị ẩn chỉ chủ comment và admin xem được
        if (comment == null ||
            (!comment.IsActive && comment.UserId != _currentUserService.UserId && !_currentUserService.IsInRole("Admin")))
            throw new NotFoundException("không tìm thấy comment.");
        var images = comment.CommentImages.Select(x => x.ImageUrl).ToList();
        return new CommentDetailsResponseDto
        {
            CommentId = comment.Id,
            ProductId = comment.ProductId,
            ProductName = comment.Product.ProductName,
            UserName = comment.User.UserName,
            IsShopComment = comment.IsShopComment,
            IsActive = comment.IsActive,
            content = comment.Content,
            LikeCount = comment.LikeCount,
            ImageCount = comment.CommentImages.Count,
            CreatedAt = comment.CreatedAt,
            UpdatedAt = comment.UpdatedAt,
            Images = images,
            ParentCommentId = comment.ParentCommentId,
            Replies = comment.Replies.OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).Select(r => ToDto(r)).ToList()
        };
    }

    // Một chỗ map entity → DTO (trước chép tay 3 lần). Trả lời cần Include User + CommentImages.
    private static CommentResponseDto ToDto(Comment x, bool includeReplies = false)
    {
        var replies = includeReplies ? (x.Replies ?? []).OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).ToList() : [];
        return new CommentResponseDto
        {
            CommentId = x.Id,
            ProductId = x.ProductId,
            ProductName = x.Product?.ProductName ?? "",
            UserName = x.User?.UserName ?? "",
            IsShopComment = x.IsShopComment,
            IsActive = x.IsActive,
            content = x.Content,
            LikeCount = x.LikeCount,
            ImageCount = x.CommentImages?.Count ?? 0,
            CreatedAt = x.CreatedAt,
            UpdatedAt = x.UpdatedAt,
            ParentCommentId = x.ParentCommentId,
            ReplyCount = includeReplies ? replies.Count : x.Replies?.Count ?? 0,
            Replies = replies.Select(r => ToDto(r)).ToList()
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
        var result = dto.Images != null && dto.Images.Any()
            ? await _imageService.UploadCommentImagesAsync(comment.Id, images, "CommentImages")
            : new UploadImagesResponseDto();
        result.CommentId = comment.Id;
        return result;
    }


    // Trả lời 1 cấp (user s14): chỉ trả lời bình luận gốc đang hiện; người trả lời = khách đã mua sản phẩm
    // hoặc shop (Admin). Câu trả lời + sự kiện "có trả lời" lưu cùng transaction (sự kiện cần Id câu trả lời).
    public async Task<UploadImagesResponseDto> ReplyToComment(
        int commentId,
        CreateCommentDto dto)
    {
        var parent = await _commentRepository.GetByIdAsync(commentId);
        if (parent == null || !parent.IsActive) throw new NotFoundException("Không tìm thấy comment.");
        if (parent.ParentCommentId != null) throw new BadRequestException("Chỉ trả lời được bình luận gốc, không trả lời một câu trả lời.");
        if (string.IsNullOrWhiteSpace(dto.Content)) throw new BadRequestException("Nội dung bình luận không được để trống.");

        var userId = _currentUserService.UserId;
        var isShop = _currentUserService.IsInRole("Admin");
        if (!isShop && !await _purchaseVerifier.HasPurchasedAsync(userId, parent.ProductId))
            throw new BadRequestException("Bạn cần mua và hoàn tất đơn hàng có sản phẩm này để trả lời bình luận.");

        var reply = new Comment
        {
            Content = dto.Content,
            ProductId = parent.ProductId,
            UserId = userId,
            IsShopComment = isShop,
            ParentCommentId = parent.Id,
            CreatedAt = DateTime.UtcNow
        };

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            await _commentRepository.AddAsync(reply);
            await _unitOfWork.SaveChangesAsync();
            _domainEvents.Add(new CommentReplied(reply.Id, parent.Id, parent.ProductId, parent.UserId, userId, isShop));
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        var result = dto.Images != null && dto.Images.Any()
            ? await _imageService.UploadCommentImagesAsync(reply.Id, dto.Images, "CommentImages")
            : new UploadImagesResponseDto();
        result.CommentId = reply.Id;
        return result;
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

        // Xóa bình luận gốc thì xóa luôn các trả lời của nó. Ảnh + lượt thích xóa cùng (FK không cascade ở DB;
        // trước đây comment đã có like → 500). Một transaction: record ảnh và job xóa file trên cloud (outbox)
        // cùng thành công hoặc cùng rollback.
        var ids = new List<int>();
        if (comment.ParentCommentId == null)
            ids.AddRange(await _commentRepository.GetReplyIdsAsync(commentId));
        ids.Add(commentId);

        var images = await _commentImageRepository.GetAllAsync(q => q.Where(x => ids.Contains(x.CommentId)));
        var likes = await _commentLikeRepository.GetAllAsync(q => q.Where(x => ids.Contains(x.CommentId)));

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

            // Trả lời trước, gốc sau (FK tự tham chiếu NO ACTION)
            foreach (var id in ids.Where(x => x != commentId))
                await _commentRepository.DeleteByIdAsync(id);
            await _unitOfWork.SaveChangesAsync();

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

    // Lượt thích chống trùng: unique (CommentId, UserId) trong DB + bộ đếm cập nhật nguyên tử (AdjustLikeCountAsync).
    // Hai request thích cùng lúc: một bên vi phạm unique → "đã thích", LikeCount chỉ +1.
    public async Task LikeComment(
        int commentId)
    {
        var comment = await _commentRepository.GetByIdAsync(commentId);
        if (comment == null || !comment.IsActive) throw new NotFoundException("Không tìm thấy comment.");
        var userId = _currentUserService.UserId;
        if (await _commentLikeRepository.GetCommentLikeByUserAndCommentId(commentId, userId) != null)
            throw new BadRequestException("Bạn đã thích comment này.");

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            await _commentLikeRepository.AddAsync(new CommentLike { UserId = userId, CommentId = comment.Id });
            await _unitOfWork.SaveChangesAsync();
            await _commentRepository.AdjustLikeCountAsync(commentId, +1);
            await _unitOfWork.CommitTransactionAsync();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw new BadRequestException("Bạn đã thích comment này.");
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    public async Task UnlikeComment(
        int commentId)
    {
        var comment = await _commentRepository.GetByIdAsync(commentId);
        if (comment == null) throw new NotFoundException("Không tìm thấy comment.");
        var userId = _currentUserService.UserId;
        var commentLike = await _commentLikeRepository.GetCommentLikeByUserAndCommentId(commentId, userId);
        if (commentLike == null) throw new BadRequestException("Bạn chưa thích comment này.");

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            await _commentLikeRepository.DeleteByIdAsync(commentLike.Id);
            await _unitOfWork.SaveChangesAsync();
            await _commentRepository.AdjustLikeCountAsync(commentId, -1);
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // Chỉ chủ comment được sửa nội dung / ảnh (id lấy từ URL, không tin client)
    private void EnsureOwner(Comment comment)
    {
        if (comment.UserId != _currentUserService.UserId)
            throw new ForbiddenException("Bạn không có quyền thao tác comment của người khác.");
    }
}
