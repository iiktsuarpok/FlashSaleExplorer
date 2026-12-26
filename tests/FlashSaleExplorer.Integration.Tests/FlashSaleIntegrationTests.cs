using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlashSaleExplorer.Integration.Tests;

public sealed class FlashSaleIntegrationTests
{
    private static async Task<Guid> CreateRetailerAsync(HttpClient admin, string name = "Tech Nord")
    {
        var resp = await admin.PostAsJsonAsync("/api/admin/retailers", new
        {
            name,
            website = "https://technord.example.ca",
            businessCategory = RetailCategory.Electronics
        });
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task ManualSale_CreatesProvenance_EnforcesPublishRules_AndLogsUnknownChannelOverride()
    {
        using var factory = new TestApiFactory();
        using var admin = await factory.CreateAuthenticatedAdminClientAsync();
        using var anon = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        // Create draft WITHOUT retailer & with Unknown channel
        var draftResp = await admin.PostAsJsonAsync("/api/admin/sales", new
        {
            title = "Mystery Weekend Sale",
            category = RetailCategory.Electronics,
            sourceLanguage = "En",
            saleChannel = "Unknown",
            discountDescription = "Up to 30% off"
        });
        Assert.Equal(HttpStatusCode.Created, draftResp.StatusCode);
        var draft = await draftResp.Content.ReadFromJsonAsync<JsonElement>();
        var saleId = draft.GetProperty("id").GetGuid();

        // Minimal manual-entry provenance exists
        var sources = draft.GetProperty("sources");
        Assert.Equal(1, sources.GetArrayLength());
        Assert.Equal("ManualEntry", sources[0].GetProperty("sourceType").GetString());

        // Not visible publicly while Draft
        var pubBefore = await anon.GetAsync($"/api/public/sales/{saleId}");
        Assert.Equal(HttpStatusCode.NotFound, pubBefore.StatusCode);

        // Publish fails because RetailerId missing AND SaleChannel is Unknown
        var failPub1 = await admin.PostAsJsonAsync($"/api/admin/sales/{saleId}/publish", new { acknowledgeUnknownChannel = false });
        Assert.Equal(HttpStatusCode.BadRequest, failPub1.StatusCode);

        // Attach retailer, keep Unknown channel
        var retailerId = await CreateRetailerAsync(admin);
        var updateResp = await admin.PutAsJsonAsync($"/api/admin/sales/{saleId}", new
        {
            retailerId,
            title = "Mystery Weekend Sale",
            category = RetailCategory.Electronics,
            sourceLanguage = "En",
            saleChannel = "Unknown",
            startDateTimeUtc = DateTime.UtcNow.AddHours(-1),
            endDateTimeUtc = DateTime.UtcNow.AddHours(5),
            timeZone = "America/Toronto"
        });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        // Still fails without explicit acknowledgement for Unknown channel
        var failPub2 = await admin.PostAsJsonAsync($"/api/admin/sales/{saleId}/publish", new { acknowledgeUnknownChannel = false });
        Assert.Equal(HttpStatusCode.BadRequest, failPub2.StatusCode);
        var problem = await failPub2.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("unknown_sale_channel", problem.GetProperty("warningCodes").EnumerateArray().Select(e => e.GetString()));

        // Succeeds WITH explicit acknowledgement
        var okPub = await admin.PostAsJsonAsync($"/api/admin/sales/{saleId}/publish", new { acknowledgeUnknownChannel = true });
        Assert.Equal(HttpStatusCode.OK, okPub.StatusCode);
        var published = await okPub.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Published", published.GetProperty("publicationStatus").GetString());
        Assert.Equal("Active", published.GetProperty("lifecycleStatus").GetString());

        // Visible publicly
        var pubDetail = await anon.GetAsync($"/api/public/sales/{saleId}");
        Assert.Equal(HttpStatusCode.OK, pubDetail.StatusCode);

        // Audit log captures acknowledgement
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var pubAudit = await db.AuditLogs.SingleAsync(a => a.Action == "PublishFlashSale" && a.EntityId == saleId.ToString());
        Assert.Contains("\"acknowledgeUnknownChannel\":true", pubAudit.DetailsJson);
    }

    [Fact]
    public async Task ManualVerification_UpdatesSaleAndAppendsImmutableHistory()
    {
        using var factory = new TestApiFactory();
        using var admin = await factory.CreateAuthenticatedAdminClientAsync();
        var retailerId = await CreateRetailerAsync(admin, "Verification Retailer");
        var createResponse = await admin.PostAsJsonAsync("/api/admin/sales", new
        {
            retailerId,
            title = "Verification Sale",
            category = RetailCategory.Electronics,
            sourceLanguage = "En",
            saleChannel = "Online",
            startDateTimeUtc = DateTime.UtcNow.AddHours(-1),
            endDateTimeUtc = DateTime.UtcNow.AddHours(2),
            timeZone = "America/Toronto"
        });
        createResponse.EnsureSuccessStatusCode();
        var saleId = (await createResponse.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("id").GetGuid();
        var publishResponse = await admin.PostAsJsonAsync(
            $"/api/admin/sales/{saleId}/publish",
            new { acknowledgeUnknownChannel = false });
        publishResponse.EnsureSuccessStatusCode();

        var verifyResponse = await admin.PostAsJsonAsync($"/api/admin/sales/{saleId}/verify", new
        {
            outcome = "VerifiedActive",
            notes = "Retailer page confirms current dates.",
            sourceHttpStatus = 200
        });

        Assert.Equal(HttpStatusCode.OK, verifyResponse.StatusCode);
        var sale = await verifyResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VerifiedActive", sale.GetProperty("verificationOutcome").GetString());
        Assert.NotNull(sale.GetProperty("lastVerifiedAtUtc").GetString());
        Assert.Equal("ManualAdmin", sale.GetProperty("verificationHistory")[0].GetProperty("method").GetString());

        using var publicClient = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var publicResponse = await publicClient.GetAsync($"/api/public/sales/{saleId}");
        Assert.Equal(HttpStatusCode.OK, publicResponse.StatusCode);
        var publicSale = await publicResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VerifiedActive", publicSale.GetProperty("verificationOutcome").GetString());

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var history = await db.VerificationHistory.SingleAsync(record => record.FlashSaleId == saleId);
        Assert.Equal("Retailer page confirms current dates.", history.Notes);
        Assert.Equal(200, history.SourceHttpStatus);
        Assert.Single(await db.AuditLogs.Where(log => log.Action == "ManualVerification").ToListAsync());
    }

    [Fact]
    public async Task PublicDiscovery_FiltersActiveUpcomingExpired_AndHidesUnpublishedOrDeleted()
    {
        using var factory = new TestApiFactory();
        using var admin = await factory.CreateAuthenticatedAdminClientAsync();
        using var anon = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var retailerId = await CreateRetailerAsync(admin, "Boutique Laval");

        async Task<Guid> CreateAndMaybePublish(string title, DateTime start, DateTime end, string channel, string category, bool publish)
        {
            var r = await admin.PostAsJsonAsync("/api/admin/sales", new
            {
                retailerId,
                title,
                category,
                sourceLanguage = "Fr",
                saleChannel = channel,
                startDateTimeUtc = start,
                endDateTimeUtc = end,
                timeZone = "America/Toronto"
            });
            r.EnsureSuccessStatusCode();
            var id = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            if (publish)
            {
                var p = await admin.PostAsJsonAsync($"/api/admin/sales/{id}/publish", new { acknowledgeUnknownChannel = false });
                p.EnsureSuccessStatusCode();
            }

            return id;
        }

        var now = DateTime.UtcNow;
        var activeId = await CreateAndMaybePublish("Active Online", now.AddHours(-2), now.AddHours(6), "Online", RetailCategory.Apparel, true);
        var upcomingId = await CreateAndMaybePublish("Upcoming Store", now.AddDays(1), now.AddDays(2), "Physical", RetailCategory.Apparel, true);
        var expiredId = await CreateAndMaybePublish("Expired Promo", now.AddDays(-5), now.AddDays(-2), "Both", RetailCategory.Electronics, true);
        await CreateAndMaybePublish("Hidden Draft", now.AddHours(-1), now.AddHours(5), "Online", RetailCategory.Apparel, false);

        // Default excludes Expired and Draft
        var defaultList = await anon.GetFromJsonAsync<JsonElement>("/api/public/sales");
        var defaultIds = defaultList.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        Assert.Equal([activeId, upcomingId], defaultIds);

        // Explicit Expired filter returns expired sale
        var expiredList = await anon.GetFromJsonAsync<JsonElement>("/api/public/sales?status=Expired");
        Assert.Single(expiredList.GetProperty("items").EnumerateArray());
        Assert.Equal(expiredId, expiredList.GetProperty("items")[0].GetProperty("id").GetGuid());

        // Channel + search filter
        var physicalList = await anon.GetFromJsonAsync<JsonElement>("/api/public/sales?channel=Physical&search=laval");
        Assert.Single(physicalList.GetProperty("items").EnumerateArray());
        Assert.Equal(upcomingId, physicalList.GetProperty("items")[0].GetProperty("id").GetGuid());

        // Soft-delete hides active sale publicly
        var del = await admin.DeleteAsync($"/api/admin/sales/{activeId}");
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);
        var afterDel = await anon.GetFromJsonAsync<JsonElement>("/api/public/sales");
        Assert.Single(afterDel.GetProperty("items").EnumerateArray());

        // Dashboard metrics reflect counts accurately
        var dash = await admin.GetFromJsonAsync<JsonElement>("/api/admin/dashboard");
        Assert.Equal(4, dash.GetProperty("totalIngestionRecords").GetInt32());
        Assert.Equal(2, dash.GetProperty("publishedSales").GetInt32()); // upcoming + expired
        Assert.Equal(1, dash.GetProperty("upcomingSales").GetInt32());
        Assert.Equal(1, dash.GetProperty("expiredSales").GetInt32());
    }
}
