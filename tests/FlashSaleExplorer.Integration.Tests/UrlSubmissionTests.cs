using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FlashSaleExplorer.Domain.Provenance;
using FlashSaleExplorer.Infrastructure.Ingestion;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlashSaleExplorer.Integration.Tests;

public sealed class UrlSubmissionApiFactory : TestApiFactory
{
    public string StoragePath { get; } = Path.Combine(Path.GetTempPath(), $"fse-raw-test-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Storage:RawIngestionPath", StoragePath);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IUrlFetcher>();
            services.AddSingleton<IUrlFetcher>(new StubUrlFetcher());
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(StoragePath))
        {
            Directory.Delete(StoragePath, recursive: true);
        }
    }
}

public sealed class StubUrlFetcher : IUrlFetcher
{
    public const string DefaultHtml = """
        <html><head><title>Weekend Flash Sale</title>
        <meta content="Limited time offers" name="description"></head>
        <body><p>Weekend flash sale online.</p>
        <script>alert("must not be extracted");</script></body></html>
        """;
    public int FetchCount { get; private set; }
    public string Html { get; set; } = DefaultHtml;

    public Task<UrlFetchResult> FetchAsync(Uri uri, CancellationToken cancellationToken)
    {
        FetchCount++;
        return Task.FromResult(new UrlFetchResult(
            Encoding.UTF8.GetBytes(Html),
            "text/html",
            uri));
    }
}

public sealed class UrlSubmissionTests : IClassFixture<UrlSubmissionApiFactory>
{
    private readonly UrlSubmissionApiFactory _factory;

    public UrlSubmissionTests(UrlSubmissionApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task UrlSubmission_PreservesContentAndCreatesReviewCandidate()
    {
        using var client = await _factory.CreateAuthenticatedAdminClientAsync();
        ((StubUrlFetcher)_factory.Services.GetRequiredService<IUrlFetcher>()).Html = StubUrlFetcher.DefaultHtml;

        var response = await client.PostAsJsonAsync(
            "/api/admin/ingestion/urls",
            new { url = "https://retailer.example/sales" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var record = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("UrlSubmission", record.GetProperty("sourceType").GetString());
        Assert.Equal("https://retailer.example/sales", record.GetProperty("originalReference").GetString());
        Assert.Equal(64, record.GetProperty("contentHash").GetString()!.Length);
        Assert.NotNull(record.GetProperty("retainUntilUtc").GetString());
        var candidateId = record.GetProperty("extractionResultIds")[0].GetGuid();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FlashSaleExplorer.Infrastructure.Persistence.AppDbContext>();
        var candidate = db.ExtractionResults.Single(result => result.Id == candidateId);
        Assert.Equal("Weekend Flash Sale", candidate.Title);
        Assert.DoesNotContain("alert", candidate.Description, StringComparison.OrdinalIgnoreCase);

        var retailerResponse = await client.PostAsJsonAsync("/api/admin/retailers", new
        {
            name = "URL Review Retailer",
            website = "https://retailer.example",
            businessCategory = "electronics"
        });
        retailerResponse.EnsureSuccessStatusCode();
        var retailerId = (await retailerResponse.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("id").GetGuid();
        var approval = await client.PostAsJsonAsync(
            $"/api/admin/ingestion/candidates/{candidateId}/approve",
            new
            {
                retailerId,
                title = candidate.Title,
                description = candidate.Description,
                sourceLanguage = "En",
                category = "electronics",
                saleChannel = "Online",
                sourceUrl = "https://retailer.example/sales",
                publish = true
            });
        Assert.Equal(HttpStatusCode.Created, approval.StatusCode);
        var saleId = (await approval.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("flashSaleId").GetGuid();

        using var publicClient = _factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var publicResponse = await publicClient.GetAsync($"/api/public/sales/{saleId}");
        Assert.Equal(HttpStatusCode.OK, publicResponse.StatusCode);
        var publicSale = await publicResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Weekend Flash Sale", publicSale.GetProperty("title").GetString());
    }

    [Fact]
    public async Task UrlSubmission_FlagsChangedContentForReview()
    {
        using var client = await _factory.CreateAuthenticatedAdminClientAsync();
        var fetcher = (StubUrlFetcher)_factory.Services.GetRequiredService<IUrlFetcher>();

        var first = await client.PostAsJsonAsync(
            "/api/admin/ingestion/urls",
            new { url = "https://retailer.example/changing-sale" });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        fetcher.Html = "<html><body><h1>Flash sale extended online</h1></body></html>";
        var second = await client.PostAsJsonAsync(
            "/api/admin/ingestion/urls",
            new { url = "https://retailer.example/changing-sale" });
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FlashSaleExplorer.Infrastructure.Persistence.AppDbContext>();
        var secondCandidate = db.ExtractionResults.OrderBy(candidate => candidate.CreatedAtUtc).Last();
        Assert.Contains("changed since the previous URL submission", secondCandidate.ValidationWarningsJson);
    }

    [Theory]
    [InlineData("http://127.0.0.1/private")]
    [InlineData("http://localhost/private")]
    [InlineData("file:///C:/private")]
    [InlineData("https://user:password@example.com/")]
    [InlineData("https://example.com:8443/")]
    [InlineData("https://example.com/?access_token=secret")]
    public async Task UrlSubmission_RejectsUnsafeOrInvalidAddress(string url)
    {
        using var client = await _factory.CreateAuthenticatedAdminClientAsync();

        var response = await client.PostAsJsonAsync("/api/admin/ingestion/urls", new { url });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}

public sealed class SafeUrlFetcherTests
{
    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("10.0.0.1", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("169.254.1.1", false)]
    [InlineData("192.168.1.2", false)]
    [InlineData("192.0.2.1", false)]
    [InlineData("198.18.0.1", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("2001::1", false)]
    [InlineData("2001:db8::1", false)]
    public void IsPublicAddress_RejectsPrivateAndReservedRanges(string address, bool expected)
    {
        Assert.Equal(expected, SafeUrlFetcher.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Fact]
    public void IsPublicAddress_RejectsIpv4MappedPrivateAddress()
    {
        Assert.False(SafeUrlFetcher.IsPublicAddress(IPAddress.Parse("::ffff:127.0.0.1")));
    }

    [Fact]
    public void ValidateRedirect_RejectsPrivateDestinationBeforeFollowingIt()
    {
        var start = new Uri("https://retailer.example/sale");

        Assert.Throws<UrlSubmissionException>(() =>
            SafeUrlFetcher.ValidateRedirect(start, new Uri("http://169.254.169.254/latest/meta-data/")));
    }
}
