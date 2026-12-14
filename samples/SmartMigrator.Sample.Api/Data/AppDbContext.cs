using Microsoft.EntityFrameworkCore;

namespace SmartMigrator.Sample.Api.Data;

/// <summary>Kütüphaneyi denemek için örnek DbContext.</summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
}

public class Product
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public decimal Price { get; set; }
    public int Stock { get; set; }
}
