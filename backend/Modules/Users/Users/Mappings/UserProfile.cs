using AutoMapper;
using ef;
using es;

public class UserProfile : Profile
{
    public UserProfile()
    {
        CreateMap<CreateUserDto, User>()
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.PendingEmail, opt => opt.Ignore())
            .ForMember(x => x.SecurityStamp, opt => opt.Ignore())
            .ForMember(x => x.EmailConfirmedAt, opt => opt.Ignore())
            .ForMember(x => x.PhoneVerifiedAt, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore())
            .ForMember(x => x.HashedPassword, opt => opt.Ignore())
            // Ảnh đại diện chỉ qua IUserAvatarService
            .ForMember(x => x.AvatarUrl, opt => opt.Ignore())
            .ForMember(x => x.AvatarPublicId, opt => opt.Ignore())
            .ForMember(x => x.Role, opt => opt.Ignore())
            .ForMember(x => x.UserAddresses, opt => opt.Ignore())
            // Khóa / đóng tài khoản chỉ qua AccountStatusService (s15c)
            .ForMember(x => x.LockedAt, opt => opt.Ignore())
            .ForMember(x => x.LockReason, opt => opt.Ignore())
            .ForMember(x => x.LockedByUserId, opt => opt.Ignore())
            .ForMember(x => x.DeletedAt, opt => opt.Ignore())
            // Yêu cầu xóa chỉ qua AccountDeletionService (s15u)
            .ForMember(x => x.DeletionRequestedAt, opt => opt.Ignore())
            .ForMember(x => x.DeletionScheduledAt, opt => opt.Ignore())
            .ForMember(x => x.DeletionReason, opt => opt.Ignore())
            .ForMember(x => x.DeletionBlockedNotifiedAt, opt => opt.Ignore())
            .ForMember(x => x.DeletionReminderSentAt, opt => opt.Ignore())
            // T1: SĐT / tên khách chỉ qua luồng tài khoản tại quầy (PosCustomerService)
            .ForMember(x => x.PhoneNumber, opt => opt.Ignore())
            .ForMember(x => x.FullName, opt => opt.Ignore());
        CreateMap<UpdateUserDto, User>()
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.PendingEmail, opt => opt.Ignore())
            // Chỉ đổi qua luồng tài khoản (AccountService), không qua cập nhật hồ sơ
            .ForMember(x => x.SecurityStamp, opt => opt.Ignore())
            .ForMember(x => x.EmailConfirmedAt, opt => opt.Ignore())
            .ForMember(x => x.PhoneVerifiedAt, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore())
            .ForMember(x => x.HashedPassword, opt => opt.Ignore())
            // Ảnh đại diện chỉ qua IUserAvatarService
            .ForMember(x => x.AvatarUrl, opt => opt.Ignore())
            .ForMember(x => x.AvatarPublicId, opt => opt.Ignore())
            .ForMember(x => x.Role, opt => opt.Ignore())
            .ForMember(x => x.UserAddresses, opt => opt.Ignore())
            // Khóa / đóng tài khoản chỉ qua AccountStatusService (s15c)
            .ForMember(x => x.LockedAt, opt => opt.Ignore())
            .ForMember(x => x.LockReason, opt => opt.Ignore())
            .ForMember(x => x.LockedByUserId, opt => opt.Ignore())
            .ForMember(x => x.DeletedAt, opt => opt.Ignore())
            // Yêu cầu xóa chỉ qua AccountDeletionService (s15u)
            .ForMember(x => x.DeletionRequestedAt, opt => opt.Ignore())
            .ForMember(x => x.DeletionScheduledAt, opt => opt.Ignore())
            .ForMember(x => x.DeletionReason, opt => opt.Ignore())
            .ForMember(x => x.DeletionBlockedNotifiedAt, opt => opt.Ignore())
            .ForMember(x => x.DeletionReminderSentAt, opt => opt.Ignore())
            // T1: SĐT / tên khách chỉ qua luồng tài khoản tại quầy (PosCustomerService)
            .ForMember(x => x.PhoneNumber, opt => opt.Ignore())
            .ForMember(x => x.FullName, opt => opt.Ignore())
            .ForMember(x => x.RoleID, opt => opt.Ignore());
        CreateMap<User, UserResponseDto>()
            .ForMember(x => x.UserID, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.RoleName, opt => opt.MapFrom(x => x.Role != null ? x.Role.RoleName : string.Empty))
            // Role hiệu lực (UserRoles) gán ở UserRepository.QueryUsersAsync
            .ForMember(x => x.Roles, opt => opt.Ignore());
    }
}