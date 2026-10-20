public class PromotionContext
{
    public List<PromotionContextItem> Items{set;get;} =[];
    // Id hạng hiện tại (0 = chưa có hạng), giữ cho tương thích
    public int UserRank{set;get;}
    // Điều kiện UserRank (user s15): so RequiredPoints của hạng khách với RequiredPoints của hạng trong điều kiện
    // (giá trị điều kiện vẫn lưu Id hạng admin chọn). Chưa có hạng = -1: thấp hơn mọi hạng.
    public int UserRankPoints{set;get;} = -1;
    public IReadOnlyDictionary<int, int> RankPointsById{set;get;} = new Dictionary<int, int>();

    public decimal OrderSubtotal{set;get;}
}