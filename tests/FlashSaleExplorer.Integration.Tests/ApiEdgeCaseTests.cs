using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FlashSaleExplorer.Domain.Common;

namespace FlashSaleExplorer.Integration.Tests;

public sealed class ApiEdgeCaseTests
{
    [Fact]
    public async Task CreateSale_RejectsInvalidDstLocalTime_WithProblemDetails()
    {
        using var factory = new TestApiFactory();
        using var admin = await factory.CreateAuthenticatedAdminClientAsync();

        // 2026-03-08 02:30 does not exist in America/Toronto (spring forward)
        var resp = await admin.PostAsJsonAsync("/api/admin/sales", new
        {
            title = "DST Edge Sale",
            category = RetailCategory.Electronics,
            sourceLanguage = "En",
            saleChannel = "Online",
            startLocalDateTime = "2026-03-08T02:30:00",
            timeZone = "America/Toronto"
        });

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Equal("application/problem+json", resp.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PublicSales_PaginatesDeterministically()
    {
        using var factory = new TestApiFactory();
        using var admin = await factory.CreateAuthenticatedAdminClientAsync();
        using var anon = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        var retResp = await admin.PostAsJsonAsync("/api/admin/retailers", new
        {
            name = "Mega Store",
            website = "https://megastore.example.ca",
            businessCategory = RetailCategory.GeneralRetail
        });
        var retailerId = (await retResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var now = DateTime.UtcNow;
        for (var i = 1; i <= 3; i++)
        {
            var r = await admin.PostAsJsonAsync("/api/admin/sales", new
            {
                retailerId,
                title = $"Sale {i}",
                category = RetailCategory.GeneralRetail,
                sourceLanguage = "En",
                saleChannel = "Online",
                startDateTimeUtc = now.AddHours(-1),
                endDateTimeUtc = now.AddHours(i * 2),
                timeZone = "America/Toronto"
            });
            var id = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var p = await admin.PostAsJsonAsync($"/api/admin/sales/{id}/publish", new { acknowledgeUnknownChannel = false });
            p.EnsureSuccessStatusCode();
        }

        var page1 = await anon.GetFromJsonAsync<JsonElement>("/api/public/sales?page=1&pageSize=2");
        Assert.Equal(3, page1.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, page1.GetProperty("totalPages").GetInt32());
        Assert.Equal(2, page1.GetProperty("items").GetArrayLength());
        Assert.Equal("Sale 1", page1.GetProperty("items")[0].GetProperty("title").GetString());

        var page2 = await anon.GetFromJsonAsync<JsonElement>("/api/public/sales?page=2&pageSize=2");
        Assert.Equal(1, page2.GetProperty("items").GetArrayLength());
        Assert.Equal("Sale 3", page2.GetProperty("items")[0].GetProperty("title").GetString());
    }
}
