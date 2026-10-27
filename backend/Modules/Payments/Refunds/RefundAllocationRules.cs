// Luật thuần: chia một khoản hoàn cho các phần thanh toán của đơn (P3: đơn tại quầy trả tiền mặt + chuyển khoản).
// Thứ tự: tiền mặt trước (chi ngay tại quầy), rồi các phần khác theo thứ tự thu; không phần nào hoàn vượt phần còn hoàn được.
// Đơn online chỉ có một payment → toàn bộ vào payment đó, như trước.
public static class RefundAllocationRules
{
    public sealed record Part(int PaymentId, bool IsCash, decimal Available);

    public static List<(int PaymentId, decimal Amount)> Allocate(decimal amount, IEnumerable<Part> parts)
    {
        var result = new List<(int PaymentId, decimal Amount)>();
        var left = amount;
        foreach (var part in parts.OrderByDescending(x => x.IsCash).ThenBy(x => x.PaymentId))
        {
            if (left <= 0m)
                break;
            var take = Math.Min(left, Math.Max(0m, part.Available));
            if (take <= 0m)
                continue;
            result.Add((part.PaymentId, take));
            left -= take;
        }
        return result;
    }
}
