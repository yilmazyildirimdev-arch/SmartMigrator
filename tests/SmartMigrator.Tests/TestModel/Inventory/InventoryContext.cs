using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SmartMigrator.Tests.TestModel.Inventory;

/// <summary>Yıkıcı değişiklik testleri için ayrı context (ShopContext testlerini etkilemesin diye).</summary>
public class InventoryContext(DbContextOptions<InventoryContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
}

public class Product
{
    public int Id { get; set; }
    public required string Name { get; set; }
    // V2: Description silindi, Sku daraltıldı, Barcode zorunlu yapıldı, Note tablosu kaldırıldı.
    [System.ComponentModel.DataAnnotations.MaxLength(20)]
    public string? Sku { get; set; }
    public required string Barcode { get; set; }
}

public class InventoryContextFactory : IDesignTimeDbContextFactory<InventoryContext>
{
    public InventoryContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<InventoryContext>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=SmartMigratorDesign;Trusted_Connection=True")
            .Options);
}
