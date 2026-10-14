using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests.Infrastructure;

public class StockConcurrencyAndErrorTests
{
    [Fact]
    public async Task Concurrent_reservations_on_the_same_stock_row_cannot_both_succeed()
    {
        using var db = new SqliteTestDb();

        // Seed HasData already has Stock rows; take one
        int stockId;
        using (var seed = db.CreateContext())
        {
            stockId = (await seed.Stocks.AsNoTracking().FirstAsync()).Id;
        }

        using var first = db.CreateContext();
        using var second = db.CreateContext();

        var a = await first.Stocks.SingleAsync(x => x.Id == stockId);
        var b = await second.Stocks.SingleAsync(x => x.Id == stockId);

        a.ReservedQuantity += 1;
        b.ReservedQuantity += 1;

        await first.SaveChangesAsync();

        // The second writer read the old ReservedQuantity: its update must fail, not overwrite
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Theory]
    [InlineData(typeof(BadRequestException), 400)]
    [InlineData(typeof(NotFoundException), 404)]
    [InlineData(typeof(ForbiddenException), 403)]
    [InlineData(typeof(ConflictException), 409)]
    [InlineData(typeof(UnauthorizedException), 401)]
    public async Task Errors_return_their_http_status(Type exceptionType, int expected)
    {
        var exception = (Exception)Activator.CreateInstance(exceptionType, "msg")!;
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await new ExceptionMiddleware(_ => throw exception, NullLogger<ExceptionMiddleware>.Instance).InvokeAsync(context);

        Assert.Equal(expected, context.Response.StatusCode);
    }

    [Fact]
    public async Task Unexpected_errors_return_500_without_internal_details()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await new ExceptionMiddleware(_ => throw new InvalidOperationException("SQL: secret table name"), NullLogger<ExceptionMiddleware>.Instance)
            .InvokeAsync(context);

        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();

        Assert.Equal(500, context.Response.StatusCode);
        Assert.DoesNotContain("secret", body);
        Assert.Equal(500, JsonDocument.Parse(body).RootElement.GetProperty("statusCode").GetInt32());
    }
}
