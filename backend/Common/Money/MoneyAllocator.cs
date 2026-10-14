// Chia một khoản tiền theo trọng số (largest remainder) ở đơn vị nhỏ nhất của tiền tệ:
// tổng các phần luôn bằng đúng khoản tiền gốc, không lệch do làm tròn.
public static class MoneyAllocator
{
    public static Dictionary<TKey, decimal> Allocate<TKey>(
        decimal amount,
        IReadOnlyList<(TKey Key, decimal Weight)> shares,
        string? currency)
        where TKey : notnull
    {
        var result = new Dictionary<TKey, decimal>();

        if (shares.Count == 0)
            return result;

        if (shares.Select(x => x.Key).Distinct().Count() != shares.Count)
            throw new ArgumentException("Khóa phân bổ bị trùng.", nameof(shares));

        if (shares.Any(x => x.Weight < 0))
            throw new ArgumentException("Trọng số phân bổ không được âm.", nameof(shares));

        var decimals = CurrencyPrecision.GetDecimals(currency);
        var factor = Pow10(decimals);

        // Khoản tiền phải đã làm tròn theo tiền tệ; làm tròn lại cho chắc
        var totalUnits = decimal.Round(amount * factor, 0, MidpointRounding.AwayFromZero);
        var sign = totalUnits < 0 ? -1m : 1m;
        totalUnits = Math.Abs(totalUnits);

        var totalWeight = shares.Sum(x => x.Weight);

        // Mọi trọng số bằng 0 -> chia đều
        var weights = totalWeight > 0
            ? shares.Select(x => x.Weight).ToList()
            : shares.Select(_ => 1m).ToList();

        if (totalWeight <= 0)
            totalWeight = shares.Count;

        var floors = new decimal[shares.Count];
        var remainders = new decimal[shares.Count];

        for (var i = 0; i < shares.Count; i++)
        {
            var exact = totalUnits * weights[i] / totalWeight;
            floors[i] = decimal.Floor(exact);
            remainders[i] = exact - floors[i];
        }

        var leftover = totalUnits - floors.Sum();

        // Đơn vị còn dư cho phần có phần dư lớn nhất; hòa thì theo thứ tự đầu vào
        var order = Enumerable.Range(0, shares.Count)
            .OrderByDescending(i => remainders[i])
            .ThenBy(i => i)
            .ToList();

        for (var n = 0; n < leftover; n++)
        {
            floors[order[n % order.Count]] += 1;
        }

        for (var i = 0; i < shares.Count; i++)
        {
            result[shares[i].Key] = sign * floors[i] / factor;
        }

        return result;
    }

    private static decimal Pow10(int decimals)
    {
        var value = 1m;

        for (var i = 0; i < decimals; i++)
            value *= 10m;

        return value;
    }
}
