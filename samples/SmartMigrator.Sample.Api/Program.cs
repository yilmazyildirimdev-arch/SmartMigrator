using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using SmartMigrator.Sample.Api.Auth;
using SmartMigrator.Sample.Api.Data;
using SmartMigrator.Sample.Api.Hooks;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

// --- SmartMigrator ---
builder.Services
    .AddSmartMigrator<AppDbContext>(builder.Configuration)
    .UseSqlServerBackup()
    .UseSqlServerHistory()
    .AddHook<SeedProductsHook>();

builder.Services.AddHealthChecks()
    .AddPendingMigrationsCheck<AppDbContext>(tags: ["ready"]);

// Örnek amaçlı yetkilendirme (bkz. DemoHeaderAuthenticationHandler)
builder.Services.AddAuthentication(DemoHeaderAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, DemoHeaderAuthenticationHandler>(DemoHeaderAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Admin", p => p.RequireRole("Admin"));

var app = builder.Build();

await app.RunMigrationsAsync<AppDbContext>();

app.UseAuthentication();
app.UseAuthorization();

app.MapMigrationStatus("/api/sistem/migrations").RequireAuthorization("Admin");
app.MapHealthChecks("/health");

app.MapGet("/", () => "SmartMigrator örnek API çalışıyor.");
app.MapGet("/api/urunler", async (AppDbContext db) => await db.Products.AsNoTracking().ToListAsync());

await app.RunAsync();
