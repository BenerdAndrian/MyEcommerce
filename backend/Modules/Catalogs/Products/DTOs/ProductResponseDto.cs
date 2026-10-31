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
        public ProductStockTracking StockTracking{set;get;}
        public bool ChangeOfMindReturnable{set;get;}
        // Chỉ có trong kết quả tạo sản phẩm không tùy chọn: Id variant mặc định vừa tạo (s15d)
        public int? DefaultVariantId{set;get;}
        // Chỉ có ở chi tiết sản phẩm (GET api/Product/{id}): thông số kỹ thuật cấp sản phẩm (s15e)
        public List<ProductAttributeResponseDto>? Attributes{set;get;}
}
