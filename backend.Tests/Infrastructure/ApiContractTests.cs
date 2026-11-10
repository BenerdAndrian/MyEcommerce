using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;

namespace backend.Tests.Infrastructure;

// Hợp đồng OpenAPI mà frontend sinh kiểu TypeScript: mọi action khai kiểu trả về, trường không-null là "required".
public class ApiContractTests
{
    private static IEnumerable<MethodInfo> Actions() =>
        typeof(ExceptionMiddleware).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
            .Where(m => m.GetCustomAttribute<ApiExplorerSettingsAttribute>()?.IgnoreApi != true);

    private static bool ReturnsUntypedResult(MethodInfo method)
    {
        var type = method.ReturnType;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
            type = type.GetGenericArguments()[0];
        return type == typeof(IActionResult) || type == typeof(Task);
    }

    // Action trả IActionResult phải khai [ProducesResponseType] / [Produces]; không thì OpenAPI không có kiểu kết quả
    // và frontend phải tự viết kiểu tay (dễ lệch với backend).
    [Fact]
    public void Every_untyped_action_declares_its_response()
    {
        var missing = Actions()
            .Where(ReturnsUntypedResult)
            .Where(m => !m.GetCustomAttributes<ProducesResponseTypeAttribute>().Any() && m.GetCustomAttribute<ProducesAttribute>() == null)
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .OrderBy(x => x)
            .ToList();

        Assert.True(missing.Count == 0, "Thiếu [ProducesResponseType]: " + string.Join(", ", missing));
    }

    private static async Task<JsonNode> SwaggerJsonAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Services.AddApiControllers().AddApplicationPart(typeof(ExceptionMiddleware).Assembly);
        builder.Services.AddApiDocumentation();
        await using var app = builder.Build();
        var document = app.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        using var writer = new StringWriter();
        document.SerializeAsV3(new OpenApiJsonWriter(writer));
        return JsonNode.Parse(writer.ToString())!;
    }

    // Sinh OpenAPI không cần DB / Redis (cùng cấu hình controller + Swagger như app thật):
    // OPENAPI_OUT=<đường dẫn> dotnet test --filter Writes_openapi_document → frontend chạy `npm run api:types`.
    [Fact]
    public async Task Writes_openapi_document_when_requested()
    {
        var target = Environment.GetEnvironmentVariable("OPENAPI_OUT");
        var json = await SwaggerJsonAsync();
        Assert.NotEmpty(json["paths"]!.AsObject());
        if (!string.IsNullOrWhiteSpace(target))
            await File.WriteAllTextAsync(target, json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    [Fact]
    public async Task Response_schemas_require_every_property_and_request_schemas_keep_defaults()
    {
        var schemas = (await SwaggerJsonAsync())["components"]!["schemas"]!;
        var order = schemas["OrderDetailDto"]!;
        var required = order["required"]!.AsArray().Select(x => x!.GetValue<string>()).ToHashSet();

        Assert.Contains("orderID", required);
        Assert.Contains("totalAmount", required);
        Assert.Contains("orderFulfillmentStatus", required);
        Assert.Contains("storeId", required);
        Assert.Contains("customerNote", required);
        Assert.True(order["properties"]!["customerNote"]!["nullable"]!.GetValue<bool>());
        Assert.Null(order["properties"]!["totalAmount"]!["nullable"]);

        // Body request: client được bỏ trường có giá trị mặc định (vd. danh sách rỗng, cờ false)
        Assert.Null(schemas["CreateStocktakeDto"]!["required"]);
    }

    // Đường dẫn GET có kiểu kết quả JSON trong OpenAPI (trừ endpoint trả file / chuyển hướng / 204)
    [Fact]
    public async Task Get_endpoints_describe_their_json_body()
    {
        var paths = (await SwaggerJsonAsync())["paths"]!.AsObject();
        var untyped = new List<string>();
        foreach (var (path, item) in paths)
        {
            if (item!["get"] is not { } get)
                continue;
            var responses = get["responses"]!.AsObject();
            var hasBody = responses.Any(r => r.Key.StartsWith('2') && r.Value!["content"] != null);
            var noBodyByDesign = responses.Any(r => r.Key is "204" or "302");
            if (!hasBody && !noBodyByDesign)
                untyped.Add(path);
        }

        Assert.True(untyped.Count == 0, "GET không có kiểu kết quả: " + string.Join(", ", untyped));
    }
}
