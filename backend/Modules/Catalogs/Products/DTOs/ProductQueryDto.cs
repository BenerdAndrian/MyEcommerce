// GET api/Product: lọc + phân trang (mặc định trang 1, 20/trang, tối đa 100).
// Search: theo tên. SortBy: newest (mặc định) | price | sold | name; Descending đảo chiều (price mặc định tăng dần).
// Giá lọc theo variant đang bán: sản phẩm có ít nhất 1 variant trong khoảng [MinPrice, MaxPrice].
public class ProductQueryDto : BaseQueryDto
{
    public int? CategoryId { get; set; }
    public int? BrandId { get; set; }
    public int? TagId { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public bool? InStock { get; set; }
    // Chỉ Admin: xem cả sản phẩm ngừng bán (null = tất cả) và lọc theo loại
    public bool? IsActive { get; set; }
    public ProductType? ProductType { get; set; }
}
