using System.Net;
using System.Text;
using CloudinaryDotNet;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace backend.Tests.Images;

// SDK thật, HTTP chỉ tới Kestrel loopback, credentials giả; không gọi tài khoản Cloudinary.
public class CloudinaryAdapterTests
{
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("synthetic file bytes for retry");
    private const string ImageResult = """{"public_id":"products/test","secure_url":"https://res.cloudinary.com/offline/image/upload/test.png"}""";
    private const string DocumentResult = """{"public_id":"purchase-documents/test.pdf"}""";
    private static CloudinarySettings Settings() => new()
    {
        CloudName = "offline", ApiKey = "test-key", ApiSecret = "test-secret"
    };

    private static IFormFile Image(string contentType = "image/png") =>
        new FormFile(new MemoryStream(Payload), 0, Payload.Length, "Image", "test.png")
        { Headers = new HeaderDictionary(), ContentType = contentType };

    [Theory]
    [InlineData(429)]
    [InlineData(503)]
    public async Task Image_retry_reopens_the_entire_file_and_maps_the_success(int status)
    {
        await using var server = await StorageServer.StartAsync(n => n == 1
            ? (status, """{"error":{"message":"temporarily unavailable"}}""") : (200, ImageResult));
        var storage = new CloudStorageService(server.Client);

        var result = await storage.UploadAsync(Image(), "products");

        Assert.Equal("products/test", result.PublicId);
        Assert.Equal("https://res.cloudinary.com/offline/image/upload/test.png", result.Url);
        Assert.Equal(2, server.Calls.Count);
        Assert.All(server.Calls, call =>
        {
            Assert.Equal("/v1_1/offline/image/upload", call.Path);
            Assert.Equal("products", call.Fields["folder"]);
            Assert.Equal("test-key", call.Fields["api_key"]);
            Assert.False(string.IsNullOrWhiteSpace(call.Fields["signature"]));
            Assert.Equal(Payload, call.File);
        });
    }

    [Fact]
    public async Task Invalid_image_never_reaches_storage_and_permanent_upload_errors_are_not_retried()
    {
        await using var server = await StorageServer.StartAsync(_ => (400, """{"error":{"message":"Invalid image file"}}"""));
        var storage = new CloudStorageService(server.Client);
        await Assert.ThrowsAsync<BadRequestException>(() => storage.UploadAsync(Image("image/svg+xml"), "products"));
        Assert.Empty(server.Calls);

        await Assert.ThrowsAsync<BadRequestException>(() => storage.UploadAsync(Image(), "products"));
        Assert.Single(server.Calls);
    }

    [Fact]
    public async Task Image_retry_stops_after_three_retries()
    {
        await using var server = await StorageServer.StartAsync(_ => (503, """{"error":{"message":"unavailable"}}"""));
        await Assert.ThrowsAsync<HttpRequestException>(() => new CloudStorageService(server.Client).UploadAsync(Image(), "products"));
        Assert.Equal(4, server.Calls.Count);
    }

    [Theory]
    [InlineData("ok")]
    [InlineData("not found")]
    public async Task Image_deletion_accepts_only_completed_or_already_missing(string outcome)
    {
        await using var server = await StorageServer.StartAsync(_ => (200, $$"""{"result":"{{outcome}}"}"""));
        await new CloudStorageService(server.Client).DeleteAsync("products/test");
        var call = Assert.Single(server.Calls);
        Assert.Equal("/v1_1/offline/image/destroy", call.Path);
        Assert.Equal("products/test", call.Fields["public_id"]);
    }

    [Fact]
    public async Task Image_deletion_failure_is_left_for_the_outbox_to_retry()
    {
        await using var server = await StorageServer.StartAsync(_ => (503, """{"error":{"message":"unavailable"}}"""));
        await Assert.ThrowsAsync<HttpRequestException>(() => new CloudStorageService(server.Client).DeleteAsync("products/test"));
        Assert.Single(server.Calls);
    }

    [Theory]
    [InlineData(429, true)]
    [InlineData(503, true)]
    [InlineData(503, false)]
    public async Task Document_retry_preserves_bytes_identity_and_private_delivery(int status, bool seekable)
    {
        await using var server = await StorageServer.StartAsync(n => n == 1
            ? (status, """{"error":{"message":"temporarily unavailable"}}""") : (200, DocumentResult));
        var storage = new CloudinaryPrivateDocumentStorage(Options.Create(Settings()), server.Client);
        await using Stream content = seekable ? new MemoryStream(Payload) : new NonSeekableStream(Payload);

        var result = await storage.UploadAsync(content, "invoice.pdf", "pdf", "purchase-documents");

        Assert.Equal(new StoredDocumentRef("purchase-documents/test.pdf", "raw", "authenticated"), result);
        Assert.Equal(2, server.Calls.Count);
        Assert.All(server.Calls, call =>
        {
            Assert.Equal("/v1_1/offline/raw/upload", call.Path);
            Assert.Equal("authenticated", call.Fields["type"]);
            Assert.Equal("false", call.Fields["overwrite"]);
            Assert.Equal("purchase-documents", call.Fields["folder"]);
            Assert.Matches("^[a-f0-9]{32}\\.pdf$", call.Fields["public_id"]);
            Assert.Equal(Payload, call.File);
        });
        Assert.Equal(server.Calls[0].Fields["public_id"], server.Calls[1].Fields["public_id"]);
        Assert.True(content.CanRead); // caller owns the input, including after SDK cleanup
    }

    [Fact]
    public async Task Document_permanent_error_is_not_retried()
    {
        await using var server = await StorageServer.StartAsync(_ => (400, """{"error":{"message":"Invalid file"}}"""));
        await using var content = new MemoryStream(Payload);
        var storage = new CloudinaryPrivateDocumentStorage(Options.Create(Settings()), server.Client);
        await Assert.ThrowsAsync<BadRequestException>(() => storage.UploadAsync(content, "test.pdf", "pdf", "documents"));
        Assert.Single(server.Calls);
    }

    [Theory]
    [InlineData("cloud")]
    [InlineData("key")]
    [InlineData("secret")]
    public async Task Missing_credentials_fail_closed_for_upload_download_and_delete(string missing)
    {
        var settings = Settings();
        if (missing == "cloud") settings.CloudName = " ";
        if (missing == "key") settings.ApiKey = " ";
        if (missing == "secret") settings.ApiSecret = " ";
        await using var server = await StorageServer.StartAsync(_ => (200, DocumentResult));
        var storage = new CloudinaryPrivateDocumentStorage(Options.Create(settings), server.Client);
        var document = new StoredDocumentRef("private/test.pdf", "raw", "authenticated");
        await using var content = new MemoryStream(Payload);
        await Assert.ThrowsAsync<InvalidOperationException>(() => storage.UploadAsync(content, "test.pdf", "pdf", "documents"));
        Assert.Throws<InvalidOperationException>(() => storage.CreateDownloadUrl(document, "test.pdf", DateTime.UtcNow.AddMinutes(5)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => storage.DeleteAsync(document));
        Assert.Empty(server.Calls);
    }

    [Fact]
    public void Document_download_link_has_a_signature_expiry_and_private_resource_type()
    {
        var storage = new CloudinaryPrivateDocumentStorage(Options.Create(Settings()));
        var expiry = new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var document = new StoredDocumentRef("documents/test.pdf", "raw", "authenticated");
        var url = new Uri(storage.CreateDownloadUrl(document, "hoa don.pdf", expiry));
        var query = QueryHelpers.ParseQuery(url.Query);
        Assert.Equal("https", url.Scheme);
        Assert.Equal("/v1_1/offline/raw/download", url.AbsolutePath);
        Assert.Equal("authenticated", query["type"].ToString());
        Assert.Equal(document.PublicId, query["public_id"].ToString());
        Assert.Equal(new DateTimeOffset(expiry).ToUnixTimeSeconds().ToString(), query["expires_at"].ToString());
        Assert.Equal("hoa don.pdf", query["target_filename"].ToString());
        Assert.Equal("true", query["attachment"].ToString());
        Assert.False(string.IsNullOrWhiteSpace(query["signature"].ToString()));
        Assert.DoesNotContain("test-secret", url.AbsoluteUri);
        var changed = QueryHelpers.ParseQuery(new Uri(storage.CreateDownloadUrl(document, "hoa don.pdf", expiry.AddMinutes(1))).Query);
        Assert.NotEqual(query["signature"].ToString(), changed["signature"].ToString());
    }

    [Theory]
    [InlineData("ok", true)]
    [InlineData("not found", true)]
    [InlineData("error", false)]
    public async Task Document_deletion_targets_the_private_raw_resource_and_checks_the_result(string outcome, bool accepted)
    {
        await using var server = await StorageServer.StartAsync(_ => (200, $$"""{"result":"{{outcome}}"}"""));
        var storage = new CloudinaryPrivateDocumentStorage(Options.Create(Settings()), server.Client);
        var document = new StoredDocumentRef("documents/test.pdf", "raw", "authenticated");
        if (accepted) await storage.DeleteAsync(document);
        else await Assert.ThrowsAsync<HttpRequestException>(() => storage.DeleteAsync(document));
        var call = Assert.Single(server.Calls);
        Assert.Equal("/v1_1/offline/raw/destroy", call.Path);
        Assert.Equal("authenticated", call.Fields["type"]);
        Assert.Equal("true", call.Fields["invalidate"]);
        Assert.Equal(document.PublicId, call.Fields["public_id"]);
    }

    [Fact]
    public async Task Cancelled_document_requests_never_reach_storage()
    {
        await using var server = await StorageServer.StartAsync(_ => (200, DocumentResult));
        var storage = new CloudinaryPrivateDocumentStorage(Options.Create(Settings()), server.Client);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await using var content = new MemoryStream(Payload);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.UploadAsync(content, "test.pdf", "pdf", "documents", cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.DeleteAsync(new("documents/test.pdf", "raw", "authenticated"), cancellation.Token));
        Assert.Empty(server.Calls);
    }

    private sealed record StorageCall(string Path, Dictionary<string, string> Fields, byte[]? File);

    private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    }

    private sealed class StorageServer(WebApplication app, Cloudinary client) : IAsyncDisposable
    {
        public Cloudinary Client { get; } = client;
        public List<StorageCall> Calls { get; } = [];

        public static async Task<StorageServer> StartAsync(Func<int, (int Status, string Json)> respond)
        {
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            var app = builder.Build();
            var client = new Cloudinary(new Account("offline", "test-key", "test-secret"));
            var server = new StorageServer(app, client);
            app.MapPost("/{**path}", async (HttpContext context) =>
            {
                var form = await context.Request.ReadFormAsync();
                byte[]? bytes = null;
                if (form.Files.Count > 0)
                {
                    await using var buffer = new MemoryStream();
                    await form.Files[0].CopyToAsync(buffer);
                    bytes = buffer.ToArray();
                }
                server.Calls.Add(new(context.Request.Path.Value!, form.ToDictionary(x => x.Key, x => x.Value.ToString()), bytes));
                var response = respond(server.Calls.Count);
                context.Response.StatusCode = response.Status;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(response.Json);
            });
            await app.StartAsync();
            client.Api.ApiBaseAddress = app.Urls.Single();
            return server;
        }

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
