using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SmartMigrator.Tests.TestModel.Bank;

/// <summary>
/// Faz 12 testleri için context. İkinci migration (BozukMigration) önce transaction DIŞINDA veriyi bozar,
/// ardından bilerek hata verir: "yarıda kalıp veriyi bozan migration" senaryosu.
/// </summary>
public class BankContext(DbContextOptions<BankContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
}

public class Account
{
    public int Id { get; set; }
    public required string Owner { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(18,2)")]
    public decimal Balance { get; set; }
}

public class BankContextFactory : IDesignTimeDbContextFactory<BankContext>
{
    public BankContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<BankContext>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=SmartMigratorDesign;Trusted_Connection=True")
            .Options);
}
