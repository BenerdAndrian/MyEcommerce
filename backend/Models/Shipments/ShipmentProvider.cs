using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

[Index(nameof(ShipmentProviderCode),IsUnique = true)]
[Table("ShipmentProviders")]
public class ShipmentProvider
{
    [Key]
    public int ShipmentProviderId{set;get;}
    public string ShipmentProviderCode{set;get;} = null!;
    public string ShipmentProviderName{set;get;} = null!;
    public bool IsActive{set;get;}
}