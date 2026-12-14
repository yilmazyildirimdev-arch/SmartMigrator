using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmartMigrator.Abstractions;
using SmartMigrator.AspNetCore;
using SmartMigrator.Models;

// app.MapMigrationStatus() ek "using" olmadan görünsün diye.
namespace Microsoft.AspNetCore.Builder;

/// <summary>Migration durum endpoint'i uzantıları.</summary>
public static class SmartMigratorEndpointExtensions
{
    /// <summary>Endpoint'in döndüğü geçmiş kaydı sayısı.</summary>
    public const int HistoryCount = 20;

    /// <summary>
    /// SmartMigrator'a kayıtlı TÜM DbContext'lerin migration durumunu JSON olarak dönen bir GET endpoint'i ekler.
    /// Endpoint salt okunurdur; migration çalıştırmaz. Yetkilendirme için <c>.RequireAuthorization(...)</c> ekleyin.
    /// <c>?preview=true</c> ile bekleyen migration'ların çalıştıracağı SQL'i ve uyarıları döner (<c>PreviewAsync</c>).
    /// </summary>
    public static RouteHandlerBuilder MapMigrationStatus(this IEndpointRouteBuilder endpoints, string pattern = "/migrations")
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        // Delegate olarak verilir ki dönen IResult yanıta yazılsın (RequestDelegate aşırı yüklemesi seçilmesin).
        Delegate handler = (HttpContext http) =>
            BuildAsync(http, http.RequestServices.GetServices<SmartMigratorContextRegistration>().Select(r => r.ContextType));
        return endpoints.MapGet(pattern, handler)
            .WithName($"SmartMigrator_Status_{pattern}")
            .WithDisplayName("SmartMigrator migration durumu");
    }

    /// <summary>Yalnızca <typeparamref name="TContext"/> için migration durumu endpoint'i ekler.</summary>
    public static RouteHandlerBuilder MapMigrationStatus<TContext>(this IEndpointRouteBuilder endpoints, string pattern)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        Delegate handler = (HttpContext http) => BuildAsync(http, [typeof(TContext)]);
        return endpoints.MapGet(pattern, handler)
            .WithName($"SmartMigrator_Status_{typeof(TContext).Name}_{pattern}")
            .WithDisplayName($"SmartMigrator migration durumu ({typeof(TContext).Name})");
    }

    private static async Task<IResult> BuildAsync(HttpContext http, IEnumerable<Type> contextTypes)
    {
        if (IsPreview(http))
            return await BuildPreviewAsync(http, contextTypes);

        var sp = http.RequestServices;
        var store = sp.GetService<IMigrationReportStore>();
        var env = sp.GetService<IHostEnvironment>()?.EnvironmentName ?? "Bilinmiyor";
        var time = sp.GetService<TimeProvider>() ?? TimeProvider.System;

        var statuses = new List<ContextMigrationStatus>();
        foreach (var type in contextTypes.Distinct())
        {
            var runner = (IMigrationRunner)sp.GetRequiredService(typeof(IMigrationRunner<>).MakeGenericType(type));
            var report = await runner.GetStatusAsync(http.RequestAborted);
            var last = store?.GetLast(type);
            IReadOnlyList<MigrationHistoryEntry> history = [];
            if (report.Success)
            {
                try { history = await runner.GetHistoryAsync(HistoryCount, http.RequestAborted); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Geçmiş okunamaması durum yanıtını bozmasın (ör. tabloya okuma izni yok).
                    history = [];
                }
            }
            statuses.Add(new ContextMigrationStatus(
                type.Name, report.Success, report.Error, report.HasPending, report.Applied, report.Pending,
                last is null ? null : LastRunInfo.From(last), history));
        }

        var response = new MigrationStatusResponse(env, time.GetUtcNow(), statuses);
        // Herhangi bir context'in durumu okunamadıysa 503 döner (izleme araçları için).
        return statuses.All(s => s.Success)
            ? Results.Ok(response)
            : Results.Json(response, statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    private static bool IsPreview(HttpContext http) =>
        http.Request.Query.TryGetValue("preview", out var v) &&
        (string.Equals(v, "true", StringComparison.OrdinalIgnoreCase) || v == "1");

    private static async Task<IResult> BuildPreviewAsync(HttpContext http, IEnumerable<Type> contextTypes)
    {
        var sp = http.RequestServices;
        var env = sp.GetService<IHostEnvironment>()?.EnvironmentName ?? "Bilinmiyor";
        var time = sp.GetService<TimeProvider>() ?? TimeProvider.System;

        var previews = new List<ContextMigrationPreview>();
        foreach (var type in contextTypes.Distinct())
        {
            var runner = (IMigrationRunner)sp.GetRequiredService(typeof(IMigrationRunner<>).MakeGenericType(type));
            var r = await runner.PreviewAsync(http.RequestAborted);
            previews.Add(new ContextMigrationPreview(
                type.Name, r.Success, r.Error, r.IsDryRun, r.Applied, r.Pending, r.DestructiveWarnings, r.GeneratedSql));
        }

        var response = new MigrationPreviewResponse(env, time.GetUtcNow(), previews);
        return previews.All(p => p.Success)
            ? Results.Ok(response)
            : Results.Json(response, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}
