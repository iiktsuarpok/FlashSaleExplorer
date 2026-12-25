using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FlashSaleExplorer.Api.Cli;
using FlashSaleExplorer.Infrastructure.Identity;
using FlashSaleExplorer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlashSaleExplorer.Integration.Tests;

public sealed class TestApiFactory : WebApplicationFactory<Program>
{
    public string DbPath { get; } = Path.Combine(Path.GetTempPath(), $"fse-api-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={DbPath};Pooling=False");
        builder.UseEnvironment("Development");
    }

    public async Task<(string Email, string Password)> SeedAdminAsync(
        string email = "admin@flashsale.test",
        string password = "Strong!Password123")
    {
        using var scope = Services.CreateScope();
        var bootstrap = scope.ServiceProvider.GetRequiredService<AdminBootstrapService>();
        var result = await bootstrap.CreateInitialAdminAsync(email, password);
        if (!result.Succeeded && !result.AlreadyExists)
        {
            throw new InvalidOperationException($"Failed to seed admin: {result.Message}");
        }

        return (email, password);
    }

    public async Task<HttpClient> CreateAuthenticatedAdminClientAsync()
    {
        var (email, password) = await SeedAdminAsync();
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = false
        });

        var csrf = await GetCsrfTokenAsync(client);
        client.DefaultRequestHeaders.Remove(AdminAuthConstants.CsrfHeaderName);
        client.DefaultRequestHeaders.Add(AdminAuthConstants.CsrfHeaderName, csrf);

        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        loginResp.EnsureSuccessStatusCode();

        // Refresh CSRF token tied to authenticated identity.
        var authCsrf = await GetCsrfTokenAsync(client);
        client.DefaultRequestHeaders.Remove(AdminAuthConstants.CsrfHeaderName);
        client.DefaultRequestHeaders.Add(AdminAuthConstants.CsrfHeaderName, authCsrf);

        return client;
    }

    public static async Task<string> GetCsrfTokenAsync(HttpClient client)
    {
        var resp = await client.GetAsync("/api/auth/csrf");
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("token").GetString()!;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && File.Exists(DbPath))
        {
            try
            {
                File.Delete(DbPath);
            }
            catch (IOException)
            {
                // Ignore temp cleanup contention.
            }
        }
    }
}

public sealed class AuthIntegrationTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _factory;

    public AuthIntegrationTests(TestApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CliBootstrap_RejectsPasswordArgument()
    {
        var exitCode = await AdminBootstrapCommand.ExecuteAsync(
            _factory.Services,
            ["bootstrap-admin", "--email", "a@b.ca", "--password", "leak"]);

        Assert.Equal(1, exitCode);
    }

    [Fact]
    public async Task BootstrapService_CreatesFirstAdminOnce_AndRecordsAuditLog()
    {
        using var localFactory = new TestApiFactory();
        using var scope = localFactory.Services.CreateScope();
        var bootstrap = scope.ServiceProvider.GetRequiredService<AdminBootstrapService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var first = await bootstrap.CreateInitialAdminAsync("first@flashsale.test", "Strong!Password123");
        Assert.True(first.Succeeded);

        var second = await bootstrap.CreateInitialAdminAsync("second@flashsale.test", "Strong!Password456");
        Assert.False(second.Succeeded);
        Assert.True(second.AlreadyExists);

        var audit = await db.AuditLogs.SingleOrDefaultAsync(a => a.Action == "BootstrapAdmin");
        Assert.NotNull(audit);
        Assert.Equal("first@flashsale.test", audit.ActorEmail);
    }

    [Fact]
    public async Task AuthMe_WhenUnauthenticated_Returns401ProblemDetails()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Login_WithoutCsrfToken_Returns400ProblemDetails()
    {
        await _factory.SeedAdminAsync();
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "admin@flashsale.test",
            password = "Strong!Password123"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Login_Me_Logout_CookieFlowWorksEndToEnd()
    {
        using var client = await _factory.CreateAuthenticatedAdminClientAsync();

        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var user = await me.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("admin@flashsale.test", user.GetProperty("email").GetString());

        var logout = await client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var meAfterLogout = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, meAfterLogout.StatusCode);
    }
}
