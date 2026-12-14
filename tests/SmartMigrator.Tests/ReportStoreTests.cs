using Microsoft.Extensions.Time.Testing;
using SmartMigrator.Models;
using SmartMigrator.Services;

namespace SmartMigrator.Tests;

public class ReportStoreTests
{
    [Fact]
    public void Keeps_last_report_per_context_with_timestamp()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));
        var store = new InMemoryMigrationReportStore(time);

        Assert.Null(store.GetLast(typeof(string)));

        store.Save(typeof(string), MigrationReport.Empty with { Error = "ilk" });
        time.Advance(TimeSpan.FromMinutes(5));
        store.Save(typeof(string), MigrationReport.Empty with { Error = "ikinci" });
        store.Save(typeof(int), MigrationReport.Empty);

        var last = store.GetLast(typeof(string))!;
        Assert.Equal("ikinci", last.Report.Error);
        Assert.Equal(time.GetUtcNow(), last.FinishedAt);
        Assert.NotNull(store.GetLast(typeof(int)));
    }
}
