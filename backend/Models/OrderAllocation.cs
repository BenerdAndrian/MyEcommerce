using System.ComponentModel.DataAnnotations;
using es;

//lưu lại data cho việc confirm order tạo shipmentItem.
//bảng này có hơi over-engineering vì giống bảng shipmentItem nhưng mình đang thiết kế chia ra chỉ khi order confirmed mới đc tạo shipment nên phải có bảng để lưu trước nên thiết kế này rất ổn và semantics, thể hiện rõ và đúng flow nghiệp vụ thực tế
public class OrderAllocation
{
    [Key]
    public int OrderAllocationId{set;get;}
    public int OrderItemId{set;get;}
    public virtual OrderItem OrderItem{set;get;} = null!;
    public int WarehouseId{set;get;}
    public virtual Warehouse Warehouse{set;get;} = null!;
    public int Quantity{set;get;}

}