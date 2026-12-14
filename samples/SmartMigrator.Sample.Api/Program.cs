using Microsoft.EntityFrameworkCore;
using SmartMigrator.Abstractions;
using SmartMigrator.DependencyInjection;
using SmartMigrator.Sample.Api.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddSmartMigrator<AppDbContext>(builder.Configuration);

var app = builder.Build();

// Faz 2 kontrolü: servis DI'dan çözümlenebiliyor mu?
using (var scope = app.Services.CreateScope())
{
    var runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner<AppDbContext>>();
    app.Logger.LogInformation("SmartMigrator çözümlendi: {Runner}", runner.GetType().Name);
}

app.MapGet("/", () => "SmartMigrator örnek API çalışıyor.");

app.Run();
