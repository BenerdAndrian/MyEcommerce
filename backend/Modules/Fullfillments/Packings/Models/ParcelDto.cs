public class ParcelDto
{
    public int ParcelId { get; set; }

    public int ParcelNumber { get; set; }


    // System calculated
    public ParcelSpecDto CalculatedSpec { get; set; } = null!;

    // Final physical spec
    public ParcelSpecDto FinalSpec { get; set; } = null!;

    public bool IsManuallyAdjusted { get; set; }= false;

    public bool IsOversized { get; set; }

    public decimal? CurrentShippingRate { get; set; }

    public string? Currency { get; set; }

    public int TotalItemQuantity { get; set; }

    // P4: mọi đơn vị trong kiện đã quét đúng mã
    public bool ScanComplete { get; set; }

    // Tiền hãng thu hộ ở kiện này (chốt lúc mua nhãn, in trên nhãn); null = không thu hộ / chưa mua nhãn
    public decimal? CodAmount { get; set; }


    public List<ParcelWarningDto> Warnings { get; set; } = [];

    public List<ParcelItemDto> Items { get; set; } = [];
}