public class PackagingResponseDto
{
    public int PackagingId{set;get;}
    public int? ProductId{set;get;}
    public int? ProductVariantId{set;get;}
    public decimal Weight{set;get;} // Gram
    public decimal Width{set;get;} //cm
    public decimal Length{set;get;} //cm
    public decimal Height {set;get;}//cm
    public string? ImageUrl{set;get;} 
    public string? Description{set;get;}
}