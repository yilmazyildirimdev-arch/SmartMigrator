using System.Collections.Concurrent;
using SmartMigrator.Abstractions;
using SmartMigrator.Models;

namespace SmartMigrator.Services;

/// <summary>Varsayılan, bellek içi <see cref="IMigrationReportStore"/>.</summary>
public sealed class InMemoryMigrationReportStore(TimeProvider? timeProvider = null) : IMigrationReportStore
{
    private readonly ConcurrentDictionary<Type, MigrationRunRecord> _records = new();
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    /// <inheritdoc />
    public void Save(Type contextType, MigrationReport report) =>
        _records[contextType] = new MigrationRunRecord(report, _time.GetUtcNow());

    /// <inheritdoc />
    public MigrationRunRecord? GetLast(Type contextType) => _records.GetValueOrDefault(contextType);
}
