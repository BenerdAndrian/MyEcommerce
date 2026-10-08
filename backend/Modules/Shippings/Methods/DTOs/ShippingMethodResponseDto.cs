public class ShippingMethodResponseDto
{
   
        public int ShipmentMethodId { set; get; }
        public string Name { set; get; } = null!;
        public string Description{set;get;} = null!;
        public decimal BaseFee{set;get;}
    
        public int EstimatedMinDays{set;get;}
        public int EstimatedMaxDays{set;get;}
        public bool isActive{set;get;}
}