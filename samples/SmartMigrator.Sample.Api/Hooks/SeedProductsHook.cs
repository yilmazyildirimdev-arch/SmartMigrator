using Microsoft.EntityFrameworkCore;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;
using SmartMigrator.Sample.Api.Data;

namespace SmartMigrator.Sample.Api.Hooks;

/// <summary>
/// Örnek seed hook'u: migration'lar uygulandıktan sonra ürün tablosu boşsa başlangıç verisi ekler.
/// Hook'lar DI'dan çözüldüğü için yapıcıda istenen servisler (ör. ILogger) kullanılabilir.
/// </summary>
public sealed class SeedProductsHook(ILogger<SeedProductsHook> logger) : IMigrationHook<AppDbContext>
{
    public Task OnBeforeMigrateAsync(AppDbContext context, IReadOnlyList<string> pending, CancellationToken ct)
    {
        logger.LogInformation("Seed hook: {Count} migration uygulanacak.", pending.Count);
        return Task.CompletedTask;
    }

    public async Task OnAfterMigrateAsync(AppDbContext context, MigrationReport report, CancellationToken ct)
    {
        if (await context.Products.AnyAsync(ct))
        {
            logger.LogInformation("Seed hook: ürün tablosu dolu, seed atlandı.");
            return;
        }

        context.Products.AddRange(
            new Product { Name = "Kurşun kalem", Price = 12.50m, Stock = 100 },
            new Product { Name = "Defter (A4)", Price = 45.00m, Stock = 40 },
            new Product { Name = "Silgi", Price = 7.90m, Stock = 250 });
        var count = await context.SaveChangesAsync(ct);
        logger.LogInformation("Seed hook: {Count} ürün eklendi.", count);
    }
}
