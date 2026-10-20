using System.Text.RegularExpressions;

namespace backend.Tests.Infrastructure;

// ExceptionMiddleware chỉ dịch NotFound/BadRequest/Forbidden/Conflict/UnAuthorized(+ lỗi DB) sang 4xx; mọi loại khác
// thành 500. s15: 57 chỗ ném DataAnnotations.ValidationException (sai tỉnh/phường, thiếu preview) và ArgumentException
// (tọa độ) trả 500 cho lỗi nhập liệu của khách. Guard này quét source để lỗi nhập liệu luôn dùng exception của dự án.
public class ExceptionTypeGuardTests
{
    // Loại không được middleware dịch và không có lý do dùng cho lỗi nghiệp vụ / nhập liệu
    private static readonly Regex Forbidden = new(@"throw\s+new\s+(ValidationException|Exception|ApplicationException)\s*\(", RegexOptions.Compiled);

    private static string BackendDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "backend", "backend.csproj")))
            dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("backend/backend.csproj"), "backend");
    }

    [Fact]
    public void Business_code_never_throws_exception_types_the_middleware_turns_into_500()
    {
        var root = BackendDirectory();
        var offenders = new[] { "Modules", "Common" }
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
            .SelectMany(file => File.ReadLines(file).Select((line, i) => (file, line, i)))
            .Where(x => Forbidden.IsMatch(x.line))
            .Select(x => $"{Path.GetRelativePath(root, x.file)}:{x.i + 1}")
            .ToList();

        // ShippingProviderFactory: mã provider không đăng ký = lỗi cấu hình nội bộ (500 là đúng), không do khách nhập
        offenders.RemoveAll(x => x.StartsWith(Path.Combine("Modules", "Shippings", "ShippingProviderFactory.cs")));

        Assert.True(offenders.Count == 0, "Dùng BadRequestException/NotFoundException...: " + string.Join(", ", offenders));
    }
}
