using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartMigrator.Options;
using SmartMigrator.Tests.Infrastructure;
using SmartMigrator.Tests.TestModel;
using SmartMigrator.Tests.TestModel.Inventory;

namespace SmartMigrator.Tests;

/// <summary>Faz 6: RunMigrationsAsync, MapMigrationStatus ve health check.</summary>
public class AspNetCoreTests
{
    private const string StatusUrl = "/api/sistem/migrations";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<WebApplication> StartAppAsync(
        string shopConnection, string? inventoryConnection = null, Action<SmartMigratorOptions>? configure = null,
        bool history = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();

        builder.Services.AddDbContext<ShopContext>(o => o.UseSqlServer(shopConnection));
        var sm = builder.Services.AddSmartMigrator<ShopContext>(o => configure?.Invoke(o));
        if (history) sm.UseSqlServerHistory();
        var health = builder.Services.AddHealthChecks().AddPendingMigrationsCheck<ShopContext>();

        if (inventoryConnection is not null)
        {
            builder.Services.AddDbContext<InventoryContext>(o => o.UseSqlServer(inventoryConnection));
            builder.Services.AddSmartMigrator<InventoryContext>(o => configure?.Invoke(o));
        }

        var app = builder.Build();
        app.MapMigrationStatus(StatusUrl);
        app.MapMigrationStatus<ShopContext>("/sadece-shop");
        app.MapHealthChecks("/health");
        await app.StartAsync(Ct);
        return app;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Json)> GetJsonAsync(WebApplication app, string url)
    {
        var response = await app.GetTestClient().GetAsync(url, Ct);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.Clone();
        return (response.StatusCode, json);
    }

    private static List<string> Strings(JsonElement e) => e.EnumerateArray().Select(x => x.GetString()!).ToList();

    [Fact]
    public async Task RunMigrationsAsync_applies_and_status_endpoint_returns_json_report()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var app = await StartAppAsync(db.ConnectionString);

        // Migration öncesi: 2 bekleyen, henüz çalıştırma yok
        var (status, before) = await GetJsonAsync(app, StatusUrl);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Development", before.GetProperty("environment").GetString());
        var ctxBefore = Assert.Single(before.GetProperty("contexts").EnumerateArray());
        Assert.Equal("ShopContext", ctxBefore.GetProperty("context").GetString());
        Assert.True(ctxBefore.GetProperty("hasPending").GetBoolean());
        Assert.Equal(2, ctxBefore.GetProperty("pending").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, ctxBefore.GetProperty("lastRun").ValueKind);

        var report = await app.RunMigrationsAsync<ShopContext>(Ct);
        Assert.True(report.Success, report.Error);

        // Migration sonrası: bekleyen yok, son çalıştırma raporu var
        var (_, after) = await GetJsonAsync(app, StatusUrl);
        var ctx = Assert.Single(after.GetProperty("contexts").EnumerateArray());
        Assert.False(ctx.GetProperty("hasPending").GetBoolean());
        Assert.Equal(2, ctx.GetProperty("applied").GetArrayLength());
        var lastRun = ctx.GetProperty("lastRun");
        Assert.True(lastRun.GetProperty("success").GetBoolean());
        Assert.Equal(2, Strings(lastRun.GetProperty("appliedThisRun")).Count);
        Assert.True(lastRun.GetProperty("durationMs").GetDouble() > 0);
    }

    [Fact]
    public async Task Status_endpoint_returns_history_when_enabled()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var app = await StartAppAsync(db.ConnectionString, history: true);

        var (_, before) = await GetJsonAsync(app, StatusUrl);
        Assert.Equal(0, before.GetProperty("contexts")[0].GetProperty("history").GetArrayLength());

        await app.RunMigrationsAsync<ShopContext>(Ct);

        var (_, after) = await GetJsonAsync(app, StatusUrl);
        var entry = Assert.Single(after.GetProperty("contexts")[0].GetProperty("history").EnumerateArray());
        Assert.True(entry.GetProperty("success").GetBoolean());
        Assert.Equal(2, entry.GetProperty("migrationIds").GetArrayLength());
        Assert.Equal("Development", entry.GetProperty("environmentName").GetString());
        Assert.False(string.IsNullOrEmpty(entry.GetProperty("libraryVersion").GetString()));
    }

    [Fact]
    public async Task Status_endpoint_lists_all_registered_contexts_and_generic_one_only_its_own()
    {
        await using var shop = await SqlServerTestDatabase.CreateAsync();
        await using var inv = await SqlServerTestDatabase.CreateAsync();
        await using var app = await StartAppAsync(shop.ConnectionString, inv.ConnectionString);

        var (_, all) = await GetJsonAsync(app, StatusUrl);
        Assert.Equal(["ShopContext", "InventoryContext"],
            all.GetProperty("contexts").EnumerateArray().Select(c => c.GetProperty("context").GetString()));

        var (_, onlyShop) = await GetJsonAsync(app, "/sadece-shop");
        Assert.Equal("ShopContext", Assert.Single(onlyShop.GetProperty("contexts").EnumerateArray()).GetProperty("context").GetString());
    }

    [Fact]
    public async Task Health_check_is_degraded_with_pending_and_healthy_after_migration()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await using var app = await StartAppAsync(db.ConnectionString);
        var client = app.GetTestClient();

        Assert.Equal("Degraded", await client.GetStringAsync("/health", Ct));

        await app.RunMigrationsAsync<ShopContext>(Ct);

        Assert.Equal("Healthy", await client.GetStringAsync("/health", Ct));
    }

    [Fact]
    public async Task Unreachable_database_gives_unhealthy_and_503()
    {
        // SQL Server gerektirmez: hiçbir şeyin dinlemediği bir porta bağlanılır.
        const string bad = "Server=tcp:127.0.0.1,1;Database=Yok;User ID=x;Password=y;Connect Timeout=1;TrustServerCertificate=True";
        await using var app = await StartAppAsync(bad);
        var client = app.GetTestClient();

        var health = await client.GetAsync("/health", Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
        Assert.Equal("Unhealthy", await health.Content.ReadAsStringAsync(Ct));

        var (status, json) = await GetJsonAsync(app, StatusUrl);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        var ctx = Assert.Single(json.GetProperty("contexts").EnumerateArray());
        Assert.False(ctx.GetProperty("success").GetBoolean());
        Assert.False(string.IsNullOrEmpty(ctx.GetProperty("error").GetString()));
    }

    [Fact]
    public async Task RunMigrationsAsync_without_registration_gives_clear_error()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddDbContext<ShopContext>(o => o.UseSqlServer("Server=.;Database=Yok"));
        await using var app = builder.Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => app.RunMigrationsAsync<ShopContext>(Ct));
        Assert.Contains("AddSmartMigrator<ShopContext>", ex.Message);
    }
}
