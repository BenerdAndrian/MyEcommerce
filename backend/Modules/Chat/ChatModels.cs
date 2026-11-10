using System.ComponentModel.DataAnnotations;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public enum ChatStatus { Pending, Open, Closed }
public enum ChatSenderKind { Customer, Staff, System, Bot }
public enum ChatContextKind { Order, Reservation, AfterSale, Product, Store }

public class ChatConversation : Entity
{
    public int? CustomerUserId { get; set; }
    public int? StoreId { get; set; }
    public int? AssignedUserId { get; set; }
    public ChatStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime OpenedAt { get; set; }
    public DateTime LastMessageAt { get; set; }
    public DateTime? FirstReplyAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public DateTime? LastAutoReplyAt { get; set; }
    public DateTime? BlockedAt { get; set; }
    public string? BlockReason { get; set; }
    public int Version { get; set; }
}

public class ChatMessage : Entity
{
    public int ConversationId { get; set; }
    public ChatConversation Conversation { get; set; } = null!;
    public int? SenderUserId { get; set; }
    public ChatSenderKind Kind { get; set; }
    public Guid ClientKey { get; set; }
    public string RequestHash { get; set; } = "";
    public string Text { get; set; } = "";
    public ChatContextKind? ContextKind { get; set; }
    public int? ContextId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ExpectedReplyAt { get; set; }
    public int? ReplyToMessageId { get; set; }
    public DateTime? ErasedAt { get; set; }
    public bool IsHidden { get; set; }
    public List<ChatAttachment> Attachments { get; set; } = [];
}

// Nullable MessageId also allows durable cleanup of files whose message could not be saved.
public class ChatAttachment : Entity
{
    public int? MessageId { get; set; }
    public ChatMessage? Message { get; set; }
    public string PublicId { get; set; } = "";
    public string ResourceType { get; set; } = "raw";
    public string DeliveryType { get; set; } = "authenticated";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public bool DeletePending { get; set; }
    public DateTime? DeletedAt { get; set; }
    public DateTime? NextDeleteAt { get; set; }
    public int DeleteAttempts { get; set; }
}

public class ChatParticipant : Entity
{
    public int ConversationId { get; set; }
    public int UserId { get; set; }
    public int LastReadMessageId { get; set; }
    public DateTime ReadAt { get; set; }
}

// Null StoreId means the brand queue, not every store. Admin has all queues.
public class ChatGrant : Entity
{
    public int? UserId { get; set; }
    public string? RoleName { get; set; }
    public int? StoreId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public int QueueKey { get; set; }
    public int GrantedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ChatRateCounter
{
    public int UserId { get; set; }
    public DateTime WindowAt { get; set; }
    public int Count { get; set; }
}

public class ChatResolution : Entity
{
    public int ConversationId { get; set; }
    public int? StoreId { get; set; }
    public int StaffUserId { get; set; }
    public DateTime ClosedAt { get; set; }
    public int? FirstResponseSeconds { get; set; }
    public int ResolutionSeconds { get; set; }
}

public class ChatSchedule : Entity
{
    public int UtcOffsetMinutes { get; set; } = 420;
    public int OpenMinute { get; set; }
    public int CloseMinute { get; set; } = 1440;
    public int DaysMask { get; set; } = 127;
    public string AutoReply { get; set; } = "Bên mình đang ngoài giờ hỗ trợ. Nhân viên sẽ phản hồi khi mở cửa trở lại.";
    public int? UpdatedByUserId { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class ChatModelConfiguration : IEntityTypeConfiguration<ChatConversation>, IEntityTypeConfiguration<ChatMessage>,
    IEntityTypeConfiguration<ChatAttachment>, IEntityTypeConfiguration<ChatParticipant>, IEntityTypeConfiguration<ChatGrant>,
    IEntityTypeConfiguration<ChatRateCounter>, IEntityTypeConfiguration<ChatResolution>, IEntityTypeConfiguration<ChatSchedule>
{
    public void Configure(EntityTypeBuilder<ChatConversation> b)
    {
        b.ToTable("ChatConversations");
        b.HasIndex(x => x.CustomerUserId).IsUnique().HasFilter("[CustomerUserId] IS NOT NULL");
        b.HasIndex(x => new { x.StoreId, x.Status, x.LastMessageAt });
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.BlockReason).HasMaxLength(500);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CustomerUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.AssignedUserId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<ChatMessage> b)
    {
        b.ToTable("ChatMessages");
        b.Property(x => x.Text).HasMaxLength(4000);
        b.Property(x => x.RequestHash).HasMaxLength(64);
        b.HasIndex(x => new { x.ConversationId, x.ClientKey }).IsUnique();
        b.HasIndex(x => new { x.ConversationId, x.Id });
        b.HasIndex(x => x.CreatedAt);
        b.HasIndex(x => x.ReplyToMessageId).IsUnique().HasFilter("[ReplyToMessageId] IS NOT NULL");
        b.HasOne(x => x.Conversation).WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.SenderUserId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<ChatAttachment> b)
    {
        b.ToTable("ChatAttachments");
        b.Property(x => x.PublicId).HasMaxLength(255);
        b.Property(x => x.ContentType).HasMaxLength(100);
        b.Property(x => x.ResourceType).HasMaxLength(30);
        b.Property(x => x.DeliveryType).HasMaxLength(30);
        b.HasIndex(x => new { x.DeletePending, x.NextDeleteAt });
        b.HasOne(x => x.Message).WithMany(x => x.Attachments).HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<ChatParticipant> b)
    {
        b.ToTable("ChatParticipants");
        b.HasIndex(x => new { x.ConversationId, x.UserId }).IsUnique();
        b.HasOne<ChatConversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<ChatGrant> b)
    {
        b.ToTable("ChatGrants", table =>
        {
            table.HasCheckConstraint("CK_ChatGrants_Queue", "[QueueKey] = COALESCE([StoreId], 0)");
            table.HasCheckConstraint("CK_ChatGrants_Subject", "([UserId] IS NULL AND [RoleName] IS NOT NULL) OR ([UserId] IS NOT NULL AND [RoleName] IS NULL)");
        });
        b.Property(x => x.RoleName).HasMaxLength(100);
        b.HasIndex(x => new { x.UserId, x.QueueKey }).IsUnique().HasFilter("[UserId] IS NOT NULL");
        b.HasIndex(x => new { x.RoleName, x.QueueKey }).IsUnique().HasFilter("[RoleName] IS NOT NULL");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<ChatRateCounter> b)
    {
        b.ToTable("ChatRateCounters"); b.HasKey(x => x.UserId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
    public void Configure(EntityTypeBuilder<ChatResolution> b)
    {
        b.ToTable("ChatResolutions");
        b.HasIndex(x => new { x.ClosedAt, x.StaffUserId });
        b.HasOne<ChatConversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<ChatSchedule> b)
    {
        b.ToTable("ChatSchedules"); b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.AutoReply).HasMaxLength(500);
    }
}

public class ChatSendDto
{
    public Guid ClientKey { get; set; }
    [StringLength(4000)] public string? Text { get; set; }
    public ChatContextKind? ContextKind { get; set; }
    public int? ContextId { get; set; }
    public List<IFormFile> Files { get; set; } = [];
}
public record ChatAttachmentDto(int Id, string ContentType, long SizeBytes);
public record ChatMessageDto(int Id, int ConversationId, int? SenderUserId, ChatSenderKind Kind, string? Text,
    ChatContextKind? ContextKind, int? ContextId, DateTime CreatedAt, DateTime? ExpectedReplyAt, bool Unavailable, List<ChatAttachmentDto> Attachments);
public record ChatMessagePage(List<ChatMessageDto> Items, int? NextBeforeId);
public record ChatConversationDto(int Id, int? CustomerUserId, int? StoreId, int? AssignedUserId, ChatStatus Status,
    DateTime LastMessageAt, bool Blocked, int LastReadMessageId, int CustomerReadMessageId, int StaffReadMessageId,
    // Cho hộp chat nhân viên: tên khách, người phụ trách (khách không thấy tên nhân viên), tin cuối (ẩn / đã xóa → null)
    string? CustomerName = null, string? AssignedUserName = null, int LastMessageId = 0, string? LastMessageText = null,
    ChatSenderKind? LastMessageKind = null);
public class ChatTransferDto { public int? StoreId { get; set; } public int? UserId { get; set; } }
public class ChatReadDto { public int MessageId { get; set; } }
public class ChatBlockDto { public bool Blocked { get; set; } [StringLength(500)] public string? Reason { get; set; } }
// Một dòng danh sách quyền xem chat: quyền cấp cho một người kèm tên đăng nhập (null = cấp theo vai trò / người dùng không còn)
// Số liệu chat theo nhân viên trong khoảng [From, To]: đã đóng (thời gian phản hồi / xử lý) + đang nhận
public sealed record ChatStaffMetricsDto(int StaffUserId, string? StaffUserName, int ClosedCount, double? AverageFirstResponseSeconds, double AverageResolutionSeconds);
public sealed record ChatStaffLoadDto(int? StaffUserId, int Count);
public sealed record ChatMetricsDto(DateTime From, DateTime To, List<ChatStaffMetricsDto> Closed, List<ChatStaffLoadDto> Active);
// Link tải ảnh chat có hạn
public sealed record ChatDownloadLinkDto(string Url, DateTime ExpiresAt);
public sealed record ChatRetentionRunDto(int Erased);
public sealed record ChatGrantRowDto(int Id, int? UserId, string? UserName, string? RoleName, int? StoreId, int GrantedByUserId, DateTime CreatedAt);
public class ChatGrantDto { public int? UserId { get; set; } [StringLength(100)] public string? RoleName { get; set; } public int? StoreId { get; set; } }
public class ChatScheduleDto
{
    [Range(-840, 840)] public int UtcOffsetMinutes { get; set; } = 420;
    [Range(0, 1439)] public int OpenMinute { get; set; }
    [Range(1, 1440)] public int CloseMinute { get; set; } = 1440;
    [Range(0, 127)] public int DaysMask { get; set; } = 127;
    [Required, StringLength(500)] public string AutoReply { get; set; } = "Bên mình đang ngoài giờ hỗ trợ. Nhân viên sẽ phản hồi khi mở cửa trở lại.";
}
