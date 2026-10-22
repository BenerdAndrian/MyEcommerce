using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Xunit.Abstractions;

namespace backend.Tests.Security;

// s15n: quét MỌI endpoint controller qua pipeline thật (AppHarness chế độ HTTP, DB SQLite riêng, không ra mạng ngoài).
// Bắt lỗi chỉ thấy ở tầng controller: [Authorize] thiếu / sai role, route / binding sai, exception chưa map → 500.
// Tham số route điền giá trị giả (id = 1, guid ngẫu nhiên, chuỗi "x"); body rỗng "{}" cho POST/PUT/PATCH.
public partial class ControllerSweepTests(ITestOutputHelper output)
{
    private sealed record Route(string Method, string Url, string Pattern, bool RequiresUser, IReadOnlyList<string[]> RoleSets, bool Multipart);

    [GeneratedRegex(@"\{\*?([^}:=?]+)(:[^}=?]+)?(=[^}?]*)?\??\}")]
    private static partial Regex Parameter();

    private static string Fill(string pattern) =>
        "/" + Parameter().Replace(pattern.TrimStart('/'), m =>
            m.Groups[2].Value.Contains("guid") ? Guid.NewGuid().ToString()
            : m.Groups[2].Value.Contains("int") || m.Groups[1].Value.EndsWith("id", StringComparison.OrdinalIgnoreCase) ? "1"
            : "x");

    private static List<Route> Routes(AppHarness app) =>
        app.ControllerEndpoints
            .SelectMany(e =>
            {
                var data = e.Metadata.GetOrderedMetadata<IAuthorizeData>();
                var anonymous = e.Metadata.GetMetadata<IAllowAnonymous>() != null;
                var roleSets = data.Where(x => !string.IsNullOrWhiteSpace(x.Roles))
                    .Select(x => x.Roles!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    .ToList();
                var methods = e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"];
                // [Consumes("multipart/form-data")]: body JSON bị loại (415) trước cả phân quyền → gửi form rỗng
                var multipart = e.Metadata.GetMetadata<IAcceptsMetadata>()?.ContentTypes
                    .Any(x => x.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase)) == true;
                return methods.Select(m => new Route(m, Fill(e.RoutePattern.RawText!), e.RoutePattern.RawText!,
                    !anonymous && data.Count > 0, roleSets, multipart));
            })
            .OrderBy(x => x.Pattern).ThenBy(x => x.Method)
            .ToList();

    private static async Task<HttpStatusCode> SendAsync(AppHarness app, Route route)
    {
        using var request = new HttpRequestMessage(new HttpMethod(route.Method), route.Url);
        if (route.Method is "POST" or "PUT" or "PATCH")
            request.Content = route.Multipart
                ? new MultipartFormDataContent { { new StringContent(""), "placeholder" } }
                : new StringContent("{}", Encoding.UTF8, "application/json");
        using var response = await app.Http.SendAsync(request);
        return response.StatusCode;
    }

    // Webhook nhà vận chuyển khi chưa cấu hình secret: 503 cố ý (không xử lý dữ liệu không xác thực được)
    private static bool FailClosedWhenUnconfigured(Route route, HttpStatusCode status) =>
        status == HttpStatusCode.ServiceUnavailable && route.Pattern.StartsWith("api/webhooks/", StringComparison.Ordinal);

    private void Report(string title, List<string> failures)
    {
        output.WriteLine($"{title}: {failures.Count}");
        foreach (var failure in failures)
            output.WriteLine("  " + failure);
    }

    [Fact]
    public async Task Every_endpoint_enforces_login_and_roles_before_running()
    {
        await using var app = await AppHarness.StartHttpAsync();
        var routes = Routes(app);
        Assert.True(routes.Count > 250, $"chỉ thấy {routes.Count} endpoint");
        var failures = new List<string>();

        // Khách vãng lai: endpoint cần đăng nhập → 401
        app.CurrentUser.Anonymous = true;
        foreach (var route in routes.Where(x => x.RequiresUser))
        {
            var status = await SendAsync(app, route);
            if (status != HttpStatusCode.Unauthorized)
                failures.Add($"anonymous {route.Method} {route.Pattern} → {(int)status}");
        }

        // Khách hàng: endpoint giới hạn role không gồm Customer → 403 (bị chặn trước action, không có tác dụng phụ)
        app.ActAs(3, "Customer");
        foreach (var route in routes.Where(x => x.RoleSets.Any(set => !set.Contains("Customer"))))
        {
            var status = await SendAsync(app, route);
            if (status != HttpStatusCode.Forbidden)
                failures.Add($"customer {route.Method} {route.Pattern} → {(int)status}");
        }

        Report("authorization failures", failures);
        Assert.Empty(failures);
    }

    [Fact]
    public async Task No_endpoint_answers_500_to_reads_or_to_empty_requests()
    {
        await using var app = await AppHarness.StartHttpAsync();
        var routes = Routes(app);
        var failures = new List<string>();

        async Task SweepAsync(string who, IEnumerable<Route> selection)
        {
            foreach (var route in selection)
            {
                app.ServerErrors.Errors.Clear();
                var status = await SendAsync(app, route);
                if ((int)status >= 500 && !FailClosedWhenUnconfigured(route, status))
                    failures.Add($"{who} {route.Method} {route.Pattern} ({route.Url}) → {(int)status} {string.Join(" / ", app.ServerErrors.Errors)}");
            }
        }

        // Đọc trước (dữ liệu seed còn nguyên), rồi request ghi với body rỗng
        app.CurrentUser.Anonymous = true;
        await SweepAsync("anonymous", routes.Where(x => !x.RequiresUser));
        app.ActAs(3, "Customer");
        await SweepAsync("customer", routes.Where(x => x.Method == "GET" && x.RoleSets.All(set => set.Contains("Customer"))));
        await app.ActAsAdminOperatorAsync(1);
        await SweepAsync("admin", routes.Where(x => x.Method == "GET"));
        await SweepAsync("admin", routes.Where(x => x.Method is "POST" or "PUT" or "PATCH"));
        await SweepAsync("admin", routes.Where(x => x.Method == "DELETE"));

        Report("5xx", failures);
        Assert.Empty(failures);
    }
}
