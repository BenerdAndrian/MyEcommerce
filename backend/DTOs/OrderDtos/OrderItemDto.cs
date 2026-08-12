using System.ComponentModel.DataAnnotations;

public class OrderItemDto
{

   public int productVariantId{set;get;}
   [Range(1,int.MaxValue)]
   public int Quantity{set;get;}
}