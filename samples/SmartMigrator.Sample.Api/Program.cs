using Microsoft.EntityFrameworkCore;
using SmartMigrator.Abstractions;
using SmartMigrator.Sample.Api.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services
    .AddSmartMigrator<AppDbContext>(builder.Configuration)
    .UseSqlServerBackup();

var app = builder.Build();

// Faz 3: migration'ları açılışta çalıştır (Faz 6'da app.RunMigrationsAsync<T>() ile değişecek)
using (var scope = app.Services.CreateScope())
{
    var runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner<AppDbContext>>();
    var report = await runner.RunAsync();
    app.Logger.LogInformation("Migration raporu: başarılı={Success}, uygulanan={Applied}, yedek={Backup}, süre={Duration}",
        report.Success, report.AppliedThisRun.Count, report.BackupPath, report.Duration);
}

app.MapGet("/", () => "SmartMigrator örnek API çalışıyor.");

await app.RunAsync();
