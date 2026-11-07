using backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Tên người dùng cho màn hình admin: một truy vấn cho cả danh sách; id rỗng / không còn người dùng → không có tên (màn hình hiện #id)
public class UserNameLookupTests
{
    [Fact]
    public async Task Returns_names_of_existing_users_and_skips_empty_or_unknown_ids()
    {
        await using var app = new AppHarness();
        var adminName = await TestFixtures.UserNameAsync(app, 1);

        var names = await app.RunAsync(sp => sp.GetRequiredService<IUserNameLookup>().GetNamesAsync([1, 1, null, 999_999]));

        Assert.Equal(new Dictionary<int, string> { [1] = adminName }, names);
        Assert.Equal(adminName, names.NameOf(1));
        Assert.Null(names.NameOf(999_999));
        Assert.Null(names.NameOf(null));
        Assert.Empty(await app.RunAsync(sp => sp.GetRequiredService<IUserNameLookup>().GetNamesAsync([null])));
    }
}
