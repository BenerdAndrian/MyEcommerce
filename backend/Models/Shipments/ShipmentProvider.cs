using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

[Index(nameof(ShipmentProviderCode),IsUnique = true)]
[Table("ShipmentProviders")]
public class ShipmentProvider
{
    public int ShipmentProviderId{set;get;}
    public string ShipmentProviderCode{set;get;} = null!;
    public string ShipmentProviderName{set;get;} = null!;

}