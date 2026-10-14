using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace backend.Tests.Infrastructure;

public class ExceptionLoggingTests
{
    private sealed class CapturingLogger : ILogger<ExceptionMiddleware>
    {
        public List<(LogLevel Level, Exception? Exception, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, exception, formatter(state, exception)));
    }

    private static async Task<(LogLevel Level, Exception? Exception, string Message)> RunAsync(Exception thrown)
    {
        var logger = new CapturingLogger();
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = "/api/payments/vnpay/ipn";
        context.Request.QueryString = new QueryString("?vnp_SecureHash=abc");
        context.Response.Body = new MemoryStream();

        await new ExceptionMiddleware(_ => throw thrown, logger).InvokeAsync(context);

        return Assert.Single(logger.Entries);
    }

    [Fact]
    public async Task Client_errors_are_logged_as_information_without_stack_or_query_string()
    {
        var entry = await RunAsync(new NotFoundException("Không tìm thấy"));

        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Null(entry.Exception);
        Assert.Contains("/api/payments/vnpay/ipn", entry.Message);
        Assert.DoesNotContain("SecureHash", entry.Message);
    }

    [Fact]
    public async Task Unexpected_errors_are_logged_as_errors_with_the_exception()
    {
        var thrown = new InvalidOperationException("boom");

        var entry = await RunAsync(thrown);

        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Same(thrown, entry.Exception);
    }
}
