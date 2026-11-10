using Infrastructure.Storage.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

// 2026-11-05: ảnh đại diện tự đổi / gỡ của người dùng (khách và nhân viên). Ảnh lên Cloudinary qua IImageService (lõi chung);
// ảnh cũ xóa qua outbox IImageDeletionJobService cùng transaction với việc đổi cột (mẫu ProductImageService / PackagingSpecService).
public class UserAvatarOptions
{
    public const string Section = "UserAvatar";
    // Giới hạn kích thước file (byte); ảnh đại diện nhỏ, hiển thị tròn
    public long MaxBytes { get; set; } = 2 * 1024 * 1024;
    public string Folder { get; set; } = "Avatars";
}

public static class UserAvatarRules
{
    // Loại file (JPEG / PNG / WebP / GIF) do CloudStorageService kiểm; ở đây chỉ kích thước
    public static string? Validate(long length, long maxBytes) =>
        length <= 0 ? "Chọn một ảnh."
        : length > maxBytes ? $"Ảnh đại diện tối đa {maxBytes / (1024 * 1024.0):0.#} MB."
        : null;
}

public interface IUserAvatarService
{
    Task<UserResponseDto> SetMineAsync(IFormFile file);
    Task<UserResponseDto> RemoveMineAsync();
}

public class UserAvatarService(
    IUserRepository users,
    ICurrentUserService currentUser,
    IImageService images,
    IImageDeletionJobService deletionJobs,
    IUnitOfWork unitOfWork,
    IUserService userService,
    TimeProvider timeProvider,
    IOptions<UserAvatarOptions> options) : IUserAvatarService
{
    public async Task<UserResponseDto> SetMineAsync(IFormFile file)
    {
        if (UserAvatarRules.Validate(file?.Length ?? 0, options.Value.MaxBytes) is { } error)
            throw new BadRequestException(error);
        var user = await LoadMineAsync();

        var result = await images.UploadImagesCore([file!], options.Value.Folder);
        var uploaded = result.imageUploadDtos.FirstOrDefault()
            ?? throw new BadRequestException($"Không tải được ảnh đại diện: {result.FailRes?.FirstOrDefault()?.Message ?? "không rõ lý do"}");

        await ReplaceAsync(user, uploaded.ImageUrl, uploaded.PublicId);
        return await userService.GetUserById(user.Id);
    }

    public async Task<UserResponseDto> RemoveMineAsync()
    {
        var user = await LoadMineAsync();
        if (user.AvatarUrl != null || user.AvatarPublicId != null)
            await ReplaceAsync(user, null, null);
        return await userService.GetUserById(user.Id);
    }

    private async Task<es.User> LoadMineAsync()
    {
        var user = await users.GetByIdAsync(currentUser.UserId);
        if (user == null || AccountStatusRules.IsDeleted(user))
            throw new NotFoundException("Không tìm thấy tài khoản.");
        return user;
    }

    // Đổi cột + hẹn xóa ảnh cũ trong một transaction: lỗi thì cả hai cùng không xảy ra
    private async Task ReplaceAsync(es.User user, string? url, string? publicId)
    {
        var oldPublicId = user.AvatarPublicId;
        await unitOfWork.BeginTransactionAsync();
        try
        {
            user.AvatarUrl = url;
            user.AvatarPublicId = publicId;
            user.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
            if (!string.IsNullOrWhiteSpace(oldPublicId) && oldPublicId != publicId)
                await deletionJobs.EnqueueDeletionAsync(oldPublicId);
            await unitOfWork.SaveChangesAsync();
            await unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }
}

[ApiController]
[Authorize]
public class UserAvatarController(IUserAvatarService avatars) : ControllerBase
{
    // multipart/form-data, trường "file"
    // Kích thước tối đa: UserAvatar:MaxBytes (mặc định 2 MB), không đặt cứng ở đây
    [HttpPut("api/User/me/avatar")]
    [ProducesResponseType<UserResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Set(IFormFile file) => Ok(await avatars.SetMineAsync(file));

    [HttpDelete("api/User/me/avatar")]
    [ProducesResponseType<UserResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Remove() => Ok(await avatars.RemoveMineAsync());
}

// Đóng tài khoản: ảnh đại diện là dữ liệu cá nhân → hẹn xóa trên cloud (outbox), cùng transaction đóng tài khoản.
// AccountStatusService gỡ AvatarUrl; ở đây gỡ PublicId và tạo job xóa (điểm mở rộng IAccountDataAnonymizer).
public sealed class UserAvatarPrivacy(IUserRepository users, IImageDeletionJobService deletionJobs) : IAccountDataAnonymizer
{
    public async Task AnonymizeAsync(int userId, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId);
        if (user == null || string.IsNullOrWhiteSpace(user.AvatarPublicId))
            return;
        await deletionJobs.EnqueueDeletionAsync(user.AvatarPublicId);
        user.AvatarPublicId = null;
        user.AvatarUrl = null;
    }
}
