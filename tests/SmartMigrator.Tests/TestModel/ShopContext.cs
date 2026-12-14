using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SmartMigrator.Tests.TestModel;

/// <summary>Entegrasyon testlerinde kullanılan, migration'ları olan örnek context.</summary>
public class ShopContext(DbContextOptions<ShopContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
}

public class Customer
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
}

public class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public decimal Total { get; set; }
}

/// <summary>`dotnet ef migrations add` için tasarım zamanı fabrikası (bağlantı kurmaz).</summary>
public class ShopContextFactory : IDesignTimeDbContextFactory<ShopContext>
{
    public ShopContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ShopContext>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=SmartMigratorDesign;Trusted_Connection=True")
            .Options);
}
