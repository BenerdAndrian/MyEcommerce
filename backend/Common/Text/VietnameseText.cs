using System.Text;
using System.Text.RegularExpressions;

public static class VietnameseText
{
    // Vần "oa/oe/uy" không có phụ âm cuối: kiểu cũ đặt dấu ở nguyên âm sau ("Hoà", "Thuỷ"),
    // kiểu mới đặt ở nguyên âm đầu ("Hòa", "Thủy"). Danh mục địa chỉ của GHN dùng kiểu mới; dữ liệu
    // hành chính của ta có cả hai kiểu. "qu" + y ("Quý") không đổi vì u thuộc phụ âm "qu".
    private static readonly Dictionary<char, (char Base, char Mark)> Toned = BuildToned();

    private static readonly Regex OldStyle = new(
        @"(?<v1>[oOuU])(?<v2>[àáảãạèéẻẽẹỳýỷỹỵÀÁẢÃẠÈÉẺẼẸỲÝỶỸỴ])(?!\p{L})",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string ModernToneMarks(string value)
    {
        var text = value.Normalize(NormalizationForm.FormC);

        return OldStyle.Replace(text, m =>
        {
            var v1 = m.Groups["v1"].Value[0];
            var v2 = m.Groups["v2"].Value[0];

            // u + y chỉ là vần "uy" khi u không đứng sau q
            if (char.ToLowerInvariant(v1) == 'u' && m.Index > 0 && char.ToLowerInvariant(text[m.Index - 1]) == 'q')
                return m.Value;

            // o chỉ đi với a/e, u chỉ đi với y
            var (baseV2, mark) = Toned[v2];
            var lowerBase = char.ToLowerInvariant(baseV2);
            if ((char.ToLowerInvariant(v1) == 'o' && lowerBase is not ('a' or 'e')) ||
                (char.ToLowerInvariant(v1) == 'u' && lowerBase != 'y'))
            {
                return m.Value;
            }

            var tonedV1 = (v1.ToString() + mark).Normalize(NormalizationForm.FormC);
            return tonedV1 + baseV2;
        });
    }

    private static Dictionary<char, (char, char)> BuildToned()
    {
        var map = new Dictionary<char, (char, char)>();

        foreach (var c in "àáảãạèéẻẽẹỳýỷỹỵÀÁẢÃẠÈÉẺẼẸỲÝỶỸỴ")
        {
            var decomposed = c.ToString().Normalize(NormalizationForm.FormD);
            map[c] = (decomposed[0], decomposed[1]);
        }

        return map;
    }
}
