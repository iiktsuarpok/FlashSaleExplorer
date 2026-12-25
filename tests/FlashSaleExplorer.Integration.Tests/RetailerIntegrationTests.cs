using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlashSaleExplorer.Integration.Tests;

public sealed class RetailerIntegrationTests
{
    [Fact]
    public async Task AdminRetailers_RequiresAuthentication()
    {
        using var factory = new TestApiFactory();
        using var client = factory.CreateClient(new()
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        var resp = await client.GetAsync("/api/admin/retailers?includeDeleted=false");
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task RetailerCrud_SoftDelete_Restore_AndSlugConflict_WorkEndToEnd()
    {
        using var factory = new TestApiFactory();
        using var admin = await factory.CreateAuthenticatedAdminClientAsync();

        // Reject non-HTTPS logo URL
        var badLogo = await admin.PostAsJsonAsync("/api/admin/retailers", new
        {
            name = "Café Québec",
            website = "https://cafequebec.example.ca",
            logoUrl = "http://insecure.example.ca/logo.png",
            businessCategory = RetailCategory.Groceries
        });
        Assert.Equal(HttpStatusCode.BadRequest, badLogo.StatusCode);

        // Create retailer
        var createdResp = await admin.PostAsJsonAsync("/api/admin/retailers", new
        {
            name = "Café Québec",
            website = "https://cafequebec.example.ca",
            logoUrl = "https://cafequebec.example.ca/logo.png",
            businessCategory = RetailCategory.Groceries,
            country = "ca"
        });
        Assert.Equal(HttpStatusCode.Created, createdResp.StatusCode);
        var created = await createdResp.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal("cafe-quebec", created.GetProperty("slug").GetString());
        Assert.Equal("CA", created.GetProperty("country").GetString());

        // Duplicate active slug returns 409
        var dup = await admin.PostAsJsonAsync("/api/admin/retailers", new
        {
            name = "Cafe Quebec",
            website = "https://dup.example.ca",
            businessCategory = RetailCategory.Groceries
        });
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);

        // Visible publicly
        using var anon = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var pubList = await anon.GetFromJsonAsync<JsonElement>("/api/public/retailers");
        Assert.Equal(1, pubList.GetArrayLength());

        // Soft-delete hides publicly
        var del = await admin.DeleteAsync($"/api/admin/retailers/{id}");
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);
        pubList = await anon.GetFromJsonAsync<JsonElement>("/api/public/retailers");
        Assert.Equal(0, pubList.GetArrayLength());

        // Restore brings it back
        var restore = await admin.PostAsync($"/api/admin/retailers/{id}/restore", null);
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        pubList = await anon.GetFromJsonAsync<JsonElement>("/api/public/retailers");
        Assert.Equal(1, pubList.GetArrayLength());

        // Audit log recorded create, delete, restore
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var actions = await db.AuditLogs
            .Where(a => a.EntityType == "Retailer" && a.EntityId == id.ToString())
            .Select(a => a.Action)
            .ToListAsync();
        Assert.Contains("CreateRetailer", actions);
        Assert.Contains("SoftDeleteRetailer", actions);
        Assert.Contains("RestoreRetailer", actions);
    }
}
