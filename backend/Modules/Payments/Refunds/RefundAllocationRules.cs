// Luật thuần: chia một khoản hoàn cho các phần thanh toán của đơn (P3: đơn tại quầy trả tiền mặt + chuyển khoản).
// - Phần bù trừ (s15v đổi hàng tại quầy: giá trị hàng trả trả thẳng cho đơn mới) lấy trước, ưu tiên phần KHÔNG phải tiền mặt
//   (tiền chuyển khoản khỏi phải chuyển trả).
// - Phần còn lại: tiền mặt trước (chi ngay tại quầy), rồi các phần khác theo thứ tự thu.
// Không phần nào vượt phần còn hoàn được. Đơn online chỉ có một payment → toàn bộ vào payment đó, như trước.
public static class RefundAllocationRules
{
    // Ghi chú của khoản hoàn bù trừ (đổi hàng tại quầy): nhận ra phần không chi tiền ở phiếu
    public const string OffsetNote = "Bù trừ vào đơn đổi hàng tại quầy";

    public sealed record Part(int PaymentId, bool IsCash, decimal Available);

    public sealed record Share(int PaymentId, decimal Amount, bool Offset);

    public static List<(int PaymentId, decimal Amount)> Allocate(decimal amount, IEnumerable<Part> parts) =>
        Allocate(amount, parts, 0m).Select(x => (x.PaymentId, x.Amount)).ToList();

    public static List<Share> Allocate(decimal amount, IEnumerable<Part> parts, decimal offset)
    {
        var available = parts.ToDictionary(x => x.PaymentId, x => Math.Max(0m, x.Available));
        var list = parts.ToList();
        var result = new List<Share>();
        var offsetLeft = Math.Min(Math.Max(0m, offset), amount);
        Take(list.OrderBy(x => x.IsCash).ThenBy(x => x.PaymentId), ref offsetLeft, true);
        var left = amount - result.Sum(x => x.Amount);
        Take(list.OrderByDescending(x => x.IsCash).ThenBy(x => x.PaymentId), ref left, false);
        return result;

        void Take(IEnumerable<Part> ordered, ref decimal remaining, bool isOffset)
        {
            foreach (var part in ordered)
            {
                if (remaining <= 0m)
                    break;
                var take = Math.Min(remaining, available[part.PaymentId]);
                if (take <= 0m)
                    continue;
                result.Add(new Share(part.PaymentId, take, isOffset));
                available[part.PaymentId] -= take;
                remaining -= take;
            }
        }
    }
}
