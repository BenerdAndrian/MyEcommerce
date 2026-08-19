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
            _logger.LogError(ex, ex.Message);
            await HandleException(context, ex);
        }
    }

    public async Task HandleException(HttpContext context, Exception ex)
    {
        context.Response.ContentType = "application/json";
       
        int statusCode = ex switch
        {
            NotFoundException => StatusCodes.Status404NotFound,
            UnauthorizedAccessException => StatusCodes.Status401Unauthorized,
            BadRequestException => StatusCodes.Status400BadRequest,
            ForbiddenException => StatusCodes.Status403Forbidden,
            ConflictException => StatusCodes.Status409Conflict,
             _ => StatusCodes.Status500InternalServerError
        };
        var response = new
        {
            statusCode,
           message = ex.Message
        };
         await context.Response.WriteAsync(
        JsonSerializer.Serialize(response));
    }
}