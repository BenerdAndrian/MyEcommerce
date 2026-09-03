public class UserVoucherResponseDto
{
    public int UserVoucherId { get; set; }

    public int PromotionVoucherId { get; set; }

    public int UserId { get; set; }

    public string Username { get; set; } = null!;

    public string? AvatarUrl { get; set; }

    public DateTime IssuedAt { get; set; }

    public DateTime? ExpiredAt { get; set; }

    public DateTime? UsedAt { get; set; }

    public bool IsUsed { get; set; }
}

public class UserVoucherDto
{
     public int UserId { set; get; }
    public int Username { set; get; }
    public string AvatarUrl { set; get; } = null!;
}