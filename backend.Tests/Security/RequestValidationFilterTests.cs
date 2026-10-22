using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace backend.Tests.Security;

// s15j: validator FluentValidation (đăng ký DI từ trước) nay chạy cho tham số action qua RequestValidationFilter.
// Dùng DI thật của ứng dụng (AppHarness) để chắc mọi validator của assembly được đăng ký và thông báo là tiếng Việt.
public class RequestValidationFilterTests
{
    private static async Task<bool> RunAsync(AppHarness app, params object?[] arguments)
    {
        await using var scope = app.CreateScope();
        var filter = new RequestValidationFilter(scope.ServiceProvider);
        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var args = arguments.Select((x, i) => (Key: $"a{i}", Value: x)).ToDictionary(x => x.Key, x => x.Value);
        var context = new ActionExecutingContext(actionContext, [], args, controller: new object());

        var called = false;
        await filter.OnActionExecutionAsync(context, () =>
        {
            called = true;
            return Task.FromResult(new ActionExecutedContext(actionContext, [], new object()));
        });
        return called;
    }

    [Fact]
    public async Task Invalid_dtos_are_rejected_with_their_messages_before_the_action_runs()
    {
        await using var app = new AppHarness();

        var error = await Assert.ThrowsAsync<BadRequestException>(() => RunAsync(app,
            new UpdatePackagingSpecDto { Weight = 0, Width = 10, Length = 10, Height = 10 }));
        Assert.Equal("Khối lượng phải lớn hơn 0.", error.Message);

        // Validator không đặt thông báo riêng: thông báo mặc định tiếng Việt
        error = await Assert.ThrowsAsync<BadRequestException>(() => RunAsync(app, new CreateBrandDto { Name = "" }));
        Assert.Contains("không được", error.Message);

        await Assert.ThrowsAsync<BadRequestException>(() => RunAsync(app, new CreateBrandDto { Name = new string('x', 101) }));
    }

    [Fact]
    public async Task Valid_dtos_and_arguments_without_a_validator_reach_the_action()
    {
        await using var app = new AppHarness();

        Assert.True(await RunAsync(app, 5, null, "text", new CreateBrandDto { Name = "Thương hiệu" },
            new UpdatePackagingSpecDto { Weight = 1, Width = 1, Length = 1, Height = 1 }));
    }
}
