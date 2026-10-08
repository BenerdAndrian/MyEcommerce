using System.ComponentModel.DataAnnotations;
using es;

public class CancelOrderRequestDto
{
    public CancellationReasons Reason { set; get; }
    [StringLength(500,ErrorMessage = "Không được vượt quá 500 ký tự.")]
    public string? Content { set; get; }
}