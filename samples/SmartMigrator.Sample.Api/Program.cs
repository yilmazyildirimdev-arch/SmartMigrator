using Microsoft.EntityFrameworkCore;
using SmartMigrator.Sample.Api.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

var app = builder.Build();

app.MapGet("/", () => "SmartMigrator örnek API çalışıyor.");

app.Run();
