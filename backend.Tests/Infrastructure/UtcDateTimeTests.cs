using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;

namespace backend.Tests.Infrastructure;

// Hợp đồng ngày giờ UTC của API (s15v): trước đây .NET đổi ngày có offset (body) và cả ngày "Z" (query) sang giờ máy chủ,
// còn ngày ra thiếu "Z" → mọi khung thời gian lệch đúng bằng múi giờ máy chủ khi máy chủ không chạy UTC.
public class UtcDateTimeTests
{
    private static readonly DateTime SevenUtc = new(2026, 10, 28, 7, 0, 0, DateTimeKind.Utc);

    public static TheoryData<string> SameInstant => new()
    {
        "2026-10-28T07:00:00Z", "2026-10-28T07:00:00+00:00", "2026-10-28T14:00:00+07:00", "2026-10-28T02:00:00-05:00",
        "2026-10-28T07:00:00"   // không offset = UTC (hợp đồng, như trước)
    };

    private sealed class Box
    {
        public DateTime At { get; set; }
        public DateTime? Maybe { get; set; }
    }

    private static JsonSerializerOptions Json()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new UtcDateTimeJsonConverter());
        return options;
    }

    [Theory]
    [MemberData(nameof(SameInstant))]
    public async Task Every_form_of_the_same_instant_becomes_the_same_utc_value_in_body_and_query(string text)
    {
        Assert.True(UtcDateTimeRules.TryParse(text, out var parsed));
        Assert.Equal((SevenUtc, DateTimeKind.Utc), (parsed, parsed.Kind));

        var body = JsonSerializer.Deserialize<Box>($"{{\"at\":\"{text}\",\"maybe\":\"{text}\"}}", Json())!;
        Assert.Equal((SevenUtc, DateTimeKind.Utc, SevenUtc), (body.At, body.At.Kind, body.Maybe));

        Assert.Equal(SevenUtc, await BindQueryAsync<DateTime?>(text));
        Assert.Equal(SevenUtc, await BindQueryAsync<DateTime>(text));
    }

    [Fact]
    public async Task Output_is_always_utc_with_z_and_bad_input_is_rejected()
    {
        // Giá trị đọc từ DB không có Kind (Unspecified) nhưng là UTC → ghi ra kèm "Z"
        var unspecified = new DateTime(2026, 10, 28, 7, 0, 0, DateTimeKind.Unspecified);
        Assert.Equal("{\"at\":\"2026-10-28T07:00:00Z\",\"maybe\":null}", JsonSerializer.Serialize(new Box { At = unspecified }, Json()));
        Assert.Contains("\"2026-10-28T07:00:00Z\"", JsonSerializer.Serialize(new Box { At = SevenUtc.ToLocalTime() }, Json()));

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Box>("{\"at\":\"28/10/2026\"}", Json()));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Box>("{\"at\":123}", Json()));
        Assert.False(UtcDateTimeRules.TryParse("ngày mai", out _));

        Assert.Null(await BindQueryAsync<DateTime?>(""));
        var (_, state) = await BindAsync<DateTime?>("abc");
        Assert.False(state.IsValid);
    }

    [Fact]
    public async Task Real_pipeline_stores_utc_from_an_offset_date_and_returns_it_with_z()
    {
        await using var app = await AppHarness.StartHttpAsync();
        app.ActAs(1, "Admin");

        var response = await app.Http.PostAsJsonAsync("/api/promotions", new
        {
            promotionCode = "UTCCHECK", promotionName = "UTC check", description = "test", isActive = true, priority = 1, usageLimit = 10,
            startedAt = "2026-10-28T14:00:00+07:00", endedAt = "2026-10-29T07:00:00Z",
            promotionTargets = new[] { new { productVariantId = 5 } },
            promotionRewards = new[] { new { promotionRewardTypes = 0, rewardApplicationScope = 0, value = 1000 } }
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("promotionId").GetInt32();

        await using (var db = app.CreateDbContext())
        {
            var stored = await db.Set<es.Promotion>().AsNoTracking().SingleAsync(x => x.Id == id);
            Assert.Equal((SevenUtc, SevenUtc.AddDays(1)), (stored.StartedAt, stored.EndedAt!.Value));
        }

        var detail = await app.Http.GetFromJsonAsync<JsonElement>($"/api/promotions/{id}");
        Assert.Equal("2026-10-28T07:00:00Z", detail.GetProperty("startedAt").GetString());

        // Query string sai → 400, không 500
        Assert.Equal(HttpStatusCode.BadRequest, (await app.Http.GetAsync("/api/Payment?from=abc")).StatusCode);
    }

    private static async Task<T?> BindQueryAsync<T>(string text) => (T?)(await BindAsync<T>(text)).Model;

    private static async Task<(object? Model, ModelStateDictionary State)> BindAsync<T>(string text)
    {
        var state = new ModelStateDictionary();
        var context = new DefaultModelBindingContext
        {
            ModelMetadata = new EmptyModelMetadataProvider().GetMetadataForType(typeof(T)),
            ModelName = "from",
            ModelState = state,
            ValueProvider = new QueryStringValueProvider(BindingSource.Query,
                new QueryCollection(new Dictionary<string, StringValues> { ["from"] = text }), CultureInfo.InvariantCulture)
        };
        await new UtcDateTimeModelBinder().BindModelAsync(context);
        return (context.Result.IsModelSet ? context.Result.Model : null, state);
    }
}
