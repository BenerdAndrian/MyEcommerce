using System.Runtime.ExceptionServices;
using System.Text.Json;

public class ExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _logger;

    public ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }catch(Exception ex)
        {
            // Lỗi nghiệp vụ/của client (4xx) là bình thường: 1 dòng Information, không stack trace
            // (trước đây log Error kèm stack cho cả 401/404, che mất lỗi thật). 5xx: Error kèm stack.
            // Không log query string (IPN/redirect có tham số thanh toán).
            if (GetStatusCode(ex) >= StatusCodes.Status500InternalServerError)
            {
                _logger.LogError(ex, "Unhandled exception for {Method} {Path} (trace {TraceId})", context.Request.Method, context.Request.Path, context.TraceIdentifier);
            }
            else if (ex is Microsoft.EntityFrameworkCore.DbUpdateException notNull && DbConstraintErrors.IsNotNullViolation(notNull))
            {
                // Trả 400 cho client nhưng là lỗi code (service chưa kiểm/điền trường bắt buộc): Warning kèm chi tiết DB
                _logger.LogWarning(ex, "NOT NULL violation for {Method} {Path} (trace {TraceId}): validate the field in the service",
                    context.Request.Method, context.Request.Path, context.TraceIdentifier);
            }
            else
            {
                _logger.LogInformation(
                    "{ExceptionType} for {Method} {Path}: {Message}",
                    ex.GetType().Name,
                    context.Request.Method,
                    context.Request.Path,
                    ex.Message);
            }

            // Response đã gửi một phần: không ghi đè được nữa, để server cắt kết nối
            if (context.Response.HasStarted)
                throw;

            await HandleException(context, ex);
        }
    }

    private static int GetStatusCode(Exception ex)
    {
        return ex switch
        {
            NotFoundException => StatusCodes.Status404NotFound,
            UnauthorizedAccessException => StatusCodes.Status401Unauthorized,
            UnauthorizedException => StatusCodes.Status401Unauthorized,
            BadRequestException => StatusCodes.Status400BadRequest,
            ForbiddenException => StatusCodes.Status403Forbidden,
            ConflictException => StatusCodes.Status409Conflict,
            RateLimitExceededException => StatusCodes.Status429TooManyRequests,
            // Dữ liệu (vd. tồn kho) bị request khác sửa cùng lúc: khách thử lại
            Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException => StatusCodes.Status409Conflict,
            // Ràng buộc DB chặn thao tác (bản ghi đang được dùng / trùng): lỗi dữ liệu của request, không phải 500
            Microsoft.EntityFrameworkCore.DbUpdateException db when
                DbConstraintErrors.IsReferenceViolation(db) || DbConstraintErrors.IsUniqueViolation(db) => StatusCodes.Status409Conflict,
            Microsoft.EntityFrameworkCore.DbUpdateException db when DbConstraintErrors.IsNotNullViolation(db) => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status500InternalServerError
        };
    }

    public async Task HandleException(HttpContext context, Exception ex)
    {
        context.Response.ContentType = "application/json";
       
        int statusCode = GetStatusCode(ex);

        // Trước đây không set status code: mọi lỗi trả HTTP 200
        context.Response.StatusCode = statusCode;

        var message = ex switch
        {
            Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException =>
                "Dữ liệu vừa được cập nhật bởi thao tác khác, vui lòng thử lại.",
            Microsoft.EntityFrameworkCore.DbUpdateException db when DbConstraintErrors.IsUniqueViolation(db) =>
                "Dữ liệu đã tồn tại.",
            Microsoft.EntityFrameworkCore.DbUpdateException db when DbConstraintErrors.IsReferenceViolation(db) =>
                "Dữ liệu đang được sử dụng hoặc tham chiếu tới bản ghi không tồn tại.",
            Microsoft.EntityFrameworkCore.DbUpdateException db when DbConstraintErrors.IsNotNullViolation(db) =>
                "Thiếu dữ liệu bắt buộc, vui lòng nhập đủ các trường.",
            // Lỗi không lường trước: không trả chi tiết nội bộ cho client (đã log ở trên)
            _ when statusCode == StatusCodes.Status500InternalServerError =>
                "Đã có lỗi xảy ra, vui lòng thử lại sau.",
            _ => ex.Message
        };

        // traceId để đối chiếu log khi khách báo lỗi (không chứa chi tiết nội bộ)
        var response = new
        {
            statusCode,
            message,
            traceId = context.TraceIdentifier
        };
         await context.Response.WriteAsync(
        JsonSerializer.Serialize(response));
    }
}
