public class WishlistResponseDto
{
    public int UserId { get; set; }

    public List<WishlistItemResponseDto> Items { get; set; } = [];
}