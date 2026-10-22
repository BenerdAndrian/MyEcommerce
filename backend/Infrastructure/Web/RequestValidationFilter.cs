using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;

// Chạy các validator FluentValidation (AbstractValidator<TDto>, đăng ký bằng AddValidatorsFromAssembly) cho mọi
// tham số action có validator. Trước s15j các validator được đăng ký DI nhưng không gì gọi (không dùng gói
// FluentValidation.AspNetCore) → chưa từng có hiệu lực. Đây là kiểm "hình dạng" dữ liệu vào (độ dài, số dương, loại
// file), cùng tầng với [StringLength]; luật nghiệp vụ vẫn nằm trong service. Lỗi → BadRequestException → 400
// {statusCode, message} như mọi lỗi khác (ExceptionMiddleware).
public sealed class RequestValidationFilter(IServiceProvider services) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument == null)
                continue;

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (services.GetService(validatorType) is not IValidator validator)
                continue;

            var result = await validator.ValidateAsync(
                new ValidationContext<object>(argument),
                context.HttpContext.RequestAborted);

            if (!result.IsValid)
                throw new BadRequestException(string.Join(" ", result.Errors.Select(x => x.ErrorMessage).Distinct()));
        }

        await next();
    }
}
