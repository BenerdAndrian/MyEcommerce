using backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Promotions;

// s15o (coverage nhánh Promotions 76 %): kiểm đầu vào khi tạo / sửa voucher và tra cứu danh sách. Hai loại promotion:
// có thời hạn (voucher phải có EndedAt ≤ hạn promotion, không dùng ValidTimeDays) và không thời hạn (voucher phải dùng
// ValidTimeDays, không có EndedAt). Mỗi dòng sai một điều kiện → 400; dòng hợp lệ → tạo được.
public class VoucherValidationTests
{
    private static IVoucherService Vouchers(IServiceProvider sp) => sp.GetRequiredService<IVoucherService>();

    private static readonly DateTime Start = DateTime.UtcNow.AddDays(-1);
    private static readonly DateTime End = DateTime.UtcNow.AddDays(5);

    private static async Task<(AppHarness App, int Fixed, int Open)> SetupAsync()
    {
        var app = new AppHarness();
        app.ActAs(1, "Admin");
        Task<PromotionResponseDto> Create(string code, DateTime? end) => app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(new CreatePromotionDto
        {
            PromotionCode = code, PromotionName = code, IsUserAppliedPromotion = true, IsActive = true, Priority = 1,
            StartedAt = Start, EndedAt = end, IsUnlimitedValidationTime = end == null, UsageLimit = 100,
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, RewardApplicationScope = RewardApplicationScope.Total, Value = 1000 }]
        }));
        var fixedTerm = await Create("FIXED1K", End);
        var open = await Create("OPEN1K", null);
        return (app, fixedTerm.PromotionId, open.PromotionId);
    }

    [Fact]
    public async Task Every_invalid_voucher_input_is_rejected_and_valid_ones_are_created()
    {
        var (app, fixedId, openId) = await SetupAsync();
        await using var _ = app;
        var counter = 0;

        CreateVoucherDto Fixed(Action<CreateVoucherDto>? change = null)
        {
            var dto = new CreateVoucherDto { PromotionId = fixedId, VoucherCode = $"V{++counter}", VoucherName = $"Voucher {counter}", StartedAt = Start, EndedAt = End.AddHours(-1) };
            change?.Invoke(dto);
            return dto;
        }

        CreateVoucherDto Open(Action<CreateVoucherDto>? change = null) =>
            Fixed(x => { x.PromotionId = openId; x.EndedAt = null; x.ValidTimeDays = TimeSpan.FromDays(7); change?.Invoke(x); });

        var invalid = new (string Case, CreateVoucherDto Dto)[]
        {
            ("promotion id 0", Fixed(x => x.PromotionId = 0)),
            ("negative usage limit", Fixed(x => x.UsageLimit = -1)),
            ("empty name", Fixed(x => x.VoucherName = " ")),
            ("empty code", Fixed(x => x.VoucherCode = "")),
            ("no start", Fixed(x => x.StartedAt = default)),
            ("start after end", Fixed(x => x.EndedAt = Start)),
            ("non-positive valid days", Open(x => x.ValidTimeDays = TimeSpan.Zero)),
            ("both end and valid days", Fixed(x => x.ValidTimeDays = TimeSpan.FromDays(1))),
            ("neither end nor valid days", Fixed(x => x.EndedAt = null)),
            ("starts before the promotion", Fixed(x => x.StartedAt = Start.AddDays(-1))),
            ("fixed promotion: ends after it", Fixed(x => x.EndedAt = End.AddDays(1))),
            ("fixed promotion: valid days instead of end", Fixed(x => { x.EndedAt = null; x.ValidTimeDays = TimeSpan.FromDays(1); })),
            ("open promotion: end instead of valid days", Open(x => { x.ValidTimeDays = null; x.EndedAt = End; })),
        };

        var accepted = new List<string>();
        foreach (var (name, dto) in invalid)
        {
            try
            {
                await app.RunAsync(sp => Vouchers(sp).CreateVoucher(dto));
                accepted.Add(name);
            }
            catch (BadRequestException)
            {
            }
        }
        Assert.Empty(accepted);

        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Vouchers(sp).CreateVoucher(Fixed(x => x.PromotionId = 999999))));
        var fixedVoucher = await app.RunAsync(sp => Vouchers(sp).CreateVoucher(Fixed()));
        var openVoucher = await app.RunAsync(sp => Vouchers(sp).CreateVoucher(Open()));
        Assert.NotEqual(fixedVoucher.PromotionVoucherId, openVoucher.PromotionVoucherId);

        // Sửa: cùng luật thời gian; dữ liệu đúng thì lưu
        UpdateVoucherDto Update(Action<UpdateVoucherDto>? change = null)
        {
            var dto = new UpdateVoucherDto { VoucherName = "V sửa", VoucherCode = "VSUA", StartedAt = Start, EndedAt = End.AddHours(-2), IsActive = true };
            change?.Invoke(dto);
            return dto;
        }

        foreach (var dto in new[] { Update(x => x.VoucherName = ""), Update(x => x.VoucherCode = " "), Update(x => x.StartedAt = default), Update(x => x.EndedAt = End.AddDays(1)) })
            await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Vouchers(sp).UpdateVoucher(fixedVoucher.PromotionVoucherId, dto)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Vouchers(sp).UpdateVoucher(999999, Update())));
        Assert.Equal("V sửa", (await app.RunAsync(sp => Vouchers(sp).UpdateVoucher(fixedVoucher.PromotionVoucherId, Update()))).VoucherName);
    }

    [Fact]
    public async Task Voucher_list_query_is_validated()
    {
        var (app, _, _) = await SetupAsync();
        await using var _d = app;

        foreach (var query in new[]
                 {
                     new QueryVoucherDto { CurrentPage = 0 }, new QueryVoucherDto { PageSize = 0 }, new QueryVoucherDto { PageSize = 101 },
                     new QueryVoucherDto { SortBy = "Password" }, new QueryVoucherDto { FromDate = End, ToDate = Start }
                 })
        {
            await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Vouchers(sp).GetAllVouchers(query)));
        }

        await app.RunAsync(sp => Vouchers(sp).GetAllVouchers(new QueryVoucherDto { SortBy = "VoucherName", Descending = true, Search = "V" }));
    }
}
