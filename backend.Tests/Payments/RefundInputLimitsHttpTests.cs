using System.Net;
using System.Net.Http.Json;
using backend.Tests.Infrastructure;

namespace backend.Tests.Payments;

// Màn Hoàn tiền gửi mã tham chiếu / lý do do Admin gõ. Chữ dài hơn cột DB phải bị chặn ở binding (400),
// không được đi tới SaveChanges rồi thành lỗi 500.
public class RefundInputLimitsHttpTests
{
    [Fact]
    public async Task Too_long_reference_or_reason_is_rejected_before_touching_the_refund()
    {
        await using var app = await AppHarness.StartHttpAsync();
        app.ActAs(1, "Admin");
        var tooLongReference = new string('R', 101);
        var tooLongNote = new string('n', 501);

        Assert.Equal(HttpStatusCode.BadRequest, (await app.Http.PostAsJsonAsync("/api/admin/payment-refunds/999999/complete",
            new { providerReference = tooLongReference })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await app.Http.PostAsJsonAsync("/api/admin/payment-refunds/999999/complete",
            new { providerReference = "FT1", note = tooLongNote })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await app.Http.PostAsJsonAsync("/api/admin/payment-refunds/999999/cancel",
            new { note = tooLongNote })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await app.Http.PostAsJsonAsync("/api/admin/payment-refunds/999999/approve",
            new { note = tooLongNote })).StatusCode);

        // Đánh thất bại tay đã bỏ (2026-11-08): route không còn
        Assert.Equal(HttpStatusCode.NotFound, (await app.Http.PostAsJsonAsync("/api/admin/payment-refunds/999999/fail",
            new { reason = "x" })).StatusCode);

        // Độ dài hợp lệ → qua binding, tới service: khoản không tồn tại → 404
        Assert.Equal(HttpStatusCode.NotFound, (await app.Http.PostAsJsonAsync("/api/admin/payment-refunds/999999/complete",
            new { providerReference = new string('R', 100) })).StatusCode);
    }
}
