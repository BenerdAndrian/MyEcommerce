using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests.Images;

// Outbox xóa ảnh trên Cloudinary (coverage s15f: service 31 %, worker 0 %): chống trùng theo PublicId, xóa xong → Completed,
// lỗi → thử lại lùi dần 30 s…1 h, 5 lần → Failed (xếp lại được), job Processing bị bỏ dở (khóa hết hạn) được nhặt lại.
public class ImageDeletionOutboxTests
{
    private static IImageDeletionJobService Jobs(IServiceProvider sp) => sp.GetRequiredService<IImageDeletionJobService>();

    private static Task RunWorkerOnceAsync(AppHarness app) =>
        new ImageDeletionOutboxWorker(app.CreateScope().ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ImageDeletionOutboxWorker>.Instance).ProcessBatchAsync(default);

    private static async Task<ImageDeletionJob> JobAsync(AppHarness app, string publicId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<ImageDeletionJob>().OrderByDescending(x => x.Id).FirstAsync(x => x.PublicId == publicId);
    }

    private static async Task MakeDueAsync(AppHarness app, string publicId)
    {
        await using var db = app.CreateDbContext();
        await db.Set<ImageDeletionJob>().Where(x => x.PublicId == publicId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextRetryAt, DateTime.UtcNow.AddSeconds(-1)));
    }

    [Fact]
    public async Task Enqueue_dedupes_and_the_worker_deletes_then_completes()
    {
        await using var app = new AppHarness();
        await Assert.ThrowsAsync<ArgumentException>(() => app.RunAsync(sp => Jobs(sp).EnqueueDeletionAsync(" ")));

        await app.RunAsync(sp => Jobs(sp).EnqueueDeletionAsync(" products/a1 "));
        await app.RunAsync(sp => Jobs(sp).EnqueueDeletionAsync("products/a1"));   // trùng → không thêm job
        await using (var db = app.CreateDbContext())
            Assert.Equal(1, await db.Set<ImageDeletionJob>().CountAsync(x => x.PublicId == "products/a1"));

        await RunWorkerOnceAsync(app);
        Assert.Contains("products/a1", app.Storage.Deleted);
        var done = await JobAsync(app, "products/a1");
        Assert.Equal(ImageDeletionJobStatus.Completed, done.Status);
        Assert.NotNull(done.ProcessedAt);

        // Đã xóa xong: xếp lại không tạo job mới, worker không gọi cloud lần 2
        await app.RunAsync(sp => Jobs(sp).EnqueueDeletionAsync("products/a1"));
        await RunWorkerOnceAsync(app);
        Assert.Single(app.Storage.Deleted, x => x == "products/a1");
    }

    [Fact]
    public async Task Failures_back_off_then_fail_after_five_attempts_and_can_be_requeued()
    {
        await using var app = new AppHarness();
        await app.RunAsync(sp => Jobs(sp).EnqueueDeletionAsync("campaigns/b2"));
        app.Storage.FailDelete = true;

        await RunWorkerOnceAsync(app);
        var first = await JobAsync(app, "campaigns/b2");
        Assert.Equal((ImageDeletionJobStatus.Pending, 1), (first.Status, first.RetryCount));
        Assert.InRange(first.NextRetryAt!.Value, DateTime.UtcNow.AddSeconds(20), DateTime.UtcNow.AddSeconds(40));   // 30 s
        Assert.Contains("cloudinary down", first.LastError);
        Assert.Empty(await app.RunAsync(sp => Jobs(sp).GetDueJobsAsync()));   // chưa tới hạn

        for (var i = 2; i <= 5; i++)
        {
            await MakeDueAsync(app, "campaigns/b2");
            await RunWorkerOnceAsync(app);
        }
        var failed = await JobAsync(app, "campaigns/b2");
        Assert.Equal((ImageDeletionJobStatus.Failed, 5, (DateTime?)null), (failed.Status, failed.RetryCount, failed.NextRetryAt));
        Assert.Empty(await app.RunAsync(sp => Jobs(sp).GetDueJobsAsync()));

        // Failed → xếp lại tạo job mới; cloud hoạt động lại → xóa được
        app.Storage.FailDelete = false;
        await app.RunAsync(sp => Jobs(sp).EnqueueDeletionAsync("campaigns/b2"));
        await RunWorkerOnceAsync(app);
        Assert.Equal(ImageDeletionJobStatus.Completed, (await JobAsync(app, "campaigns/b2")).Status);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => app.RunAsync(sp => Jobs(sp).GetDueJobsAsync(0)));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => app.RunAsync(sp => Jobs(sp).MarkCompletedAsync(999999)));
    }

    [Fact]
    public async Task Abandoned_processing_job_is_picked_up_again_after_its_lock_expires()
    {
        await using var app = new AppHarness();
        await app.RunAsync(sp => Jobs(sp).EnqueueDeletionAsync("comments/c3"));
        var job = await JobAsync(app, "comments/c3");
        await app.RunAsync(sp => Jobs(sp).MarkProcessingAsync(job.Id));   // worker chết ngay sau khi nhận job
        Assert.Empty(await app.RunAsync(sp => Jobs(sp).GetDueJobsAsync()));   // đang khóa 5 phút

        await using (var db = app.CreateDbContext())
            await db.Set<ImageDeletionJob>().Where(x => x.Id == job.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.LockedUntil, DateTime.UtcNow.AddSeconds(-1)));
        await RunWorkerOnceAsync(app);
        Assert.Equal(ImageDeletionJobStatus.Completed, (await JobAsync(app, "comments/c3")).Status);

        // Đánh dấu Processing / Failed trên job đã Completed: không đổi gì
        await app.RunAsync(sp => Jobs(sp).MarkProcessingAsync(job.Id));
        await app.RunAsync(sp => Jobs(sp).MarkFailedAsync(job.Id, "late"));
        Assert.Equal(ImageDeletionJobStatus.Completed, (await JobAsync(app, "comments/c3")).Status);
    }
}
