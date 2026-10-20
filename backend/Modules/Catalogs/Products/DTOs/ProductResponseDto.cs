public class ProductResponseDto
{
        public int ProductID{set;get;}
        public string? PrimaryImageUrl{set;get;}
        // Giá thấp/cao nhất của các variant đang bán (0 khi chưa có variant)
        public decimal MaxPrice{set;get;}
        public decimal MinPrice{set;get;}

        public string ProductName{set;get;} = null!;
        public int CategoryID{set;get;}
        public int? BrandId{set;get;}
        public string Description{set;get;} = "";
        public int SoldQuantity{set;get;}
        //còn hàng ko
        public bool onStock{set;get;}
        // Admin: trạng thái bán + loại (Regular/Gift). Khách chỉ thấy sản phẩm đang bán.
        public bool IsActive{set;get;}
        public ProductType ProductType{set;get;}
}
