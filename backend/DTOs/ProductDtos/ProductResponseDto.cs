public class ProductResponseDto
{
        public int ProductID{set;get;}
        public string PrimaryImageUrl{set;get;} = null!;
        public decimal MaxPrice{set;get;}
        public decimal MinPrice{set;get;}

        public string ProductName{set;get;}
        public int CategoryID{set;get;}
        public string Description{set;get;}
        public int SoldQuantity{set;get;}
        //còn hàng ko
        public bool onStock{set;get;}
}