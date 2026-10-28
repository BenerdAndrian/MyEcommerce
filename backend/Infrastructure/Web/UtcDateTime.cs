using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

// Hợp đồng ngày giờ của API (s15v, user 2026-10-28 "truy vết lỗi ngày giờ"): hệ thống lưu và so sánh mọi DateTime theo UTC
// (DateTime.UtcNow). Mặc định .NET lại đổi theo múi giờ MÁY CHỦ: System.Text.Json đổi chuỗi có offset ("+07:00", "+00:00")
// sang giờ máy chủ (Kind Local), binder query string đổi cả chuỗi "Z" sang giờ máy chủ, và giá trị đọc từ DB (Kind
// Unspecified) ghi ra không có "Z" nên trình duyệt hiểu là giờ địa phương → trên máy chủ không chạy UTC mọi khung thời gian
// lệch đúng bằng offset. Một luật cho mọi đường vào / ra:
// - vào (body JSON, query, route): có "Z" / offset → đổi đúng sang UTC; không offset → coi là UTC (như trước);
// - ra (body JSON, SignalR): luôn UTC kèm "Z".
public static class UtcDateTimeRules
{
    private const DateTimeStyles Styles = DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal;

    public static bool TryParse(string? text, out DateTime utc)
    {
        if (DateTime.TryParse(text?.Trim(), CultureInfo.InvariantCulture, Styles, out utc))
            return true;
        utc = default;
        return false;
    }

    // Giá trị trong bộ nhớ → UTC: đọc từ DB (Unspecified) vốn là UTC; Local (hiếm, thư viện ngoài) đổi đúng sang UTC
    public static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}

// Body JSON + SignalR. Converter cho DateTime cũng áp cho DateTime? (System.Text.Json tự bọc nullable)
public sealed class UtcDateTimeJsonConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // Giữ định dạng ISO 8601 chặt như mặc định (TryGetDateTime), rồi đổi theo luật UTC ở trên
        if (reader.TokenType != JsonTokenType.String || !reader.TryGetDateTime(out _) || !UtcDateTimeRules.TryParse(reader.GetString(), out var utc))
            throw new JsonException("Ngày giờ không hợp lệ (ISO 8601, ví dụ 2026-10-28T07:00:00Z).");
        return utc;
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(UtcDateTimeRules.ToUtc(value));
}

// Query string / route (binder mặc định dùng DateTime.Parse → giờ máy chủ)
public sealed class UtcDateTimeModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var value = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (value == ValueProviderResult.None)
            return Task.CompletedTask;
        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, value);

        var text = value.FirstValue;
        if (string.IsNullOrWhiteSpace(text) && Nullable.GetUnderlyingType(bindingContext.ModelType) != null)
        {
            bindingContext.Result = ModelBindingResult.Success(null);
            return Task.CompletedTask;
        }
        if (!UtcDateTimeRules.TryParse(text, out var utc))
        {
            bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, $"Ngày giờ không hợp lệ: {text}.");
            return Task.CompletedTask;
        }
        bindingContext.Result = ModelBindingResult.Success(utc);
        return Task.CompletedTask;
    }
}

public sealed class UtcDateTimeModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        context.Metadata.UnderlyingOrModelType == typeof(DateTime) ? new UtcDateTimeModelBinder() : null;
}

public static class ApiControllersRegistration
{
    // Một chỗ đăng ký controller cho app thật và test harness HTTP: validator + hợp đồng ngày giờ UTC
    public static IMvcBuilder AddApiControllers(this IServiceCollection services) =>
        services.AddControllers(options =>
            {
                // RequestValidationFilter: chạy validator FluentValidation của tham số action (trước s15j không gì gọi)
                options.Filters.Add<RequestValidationFilter>();
                options.ModelBinderProviders.Insert(0, new UtcDateTimeModelBinderProvider());
            })
            .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter()));
}
