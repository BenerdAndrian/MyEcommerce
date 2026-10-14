namespace backend.Tests.Infrastructure;

public class ModelTests
{
    [Fact]
    public void Store_model_builds_and_schema_can_be_created()
    {
        using var db = new SqliteTestDb();
        using var context = db.CreateContext();

        Assert.NotNull(context.Model.FindEntityType(typeof(PromotionUsageReservation)));
        Assert.NotNull(context.Model.FindEntityType(typeof(ExchangeRate)));
    }
}
