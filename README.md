# SmartMigrator

EF Core projeleri için yeniden kullanılabilir **otomatik migration** kütüphanesi. Uygulama açılışında
bekleyen migration'ları ortam korumasıyla, yedek alarak ve raporlayarak uygular; tek satırla eklenir.

```csharp
builder.Services
    .AddSmartMigrator<AppDbContext>(builder.Configuration)
    .UseSqlServerBackup();

var app = builder.Build();
await app.RunMigrationsAsync<AppDbContext>();
app.MapMigrationStatus("/api/sistem/migrations").RequireAuthorization("Admin");
```

## İçindekiler

- [Özellikler](#özellikler)
- [Paketler](#paketler)
- [Kurulum](#kurulum)
- [Hızlı başlangıç](#hızlı-başlangıç)
- [Ayarlar (appsettings)](#ayarlar-appsettings)
- [Nasıl çalışır?](#nasıl-çalışır)
- [Yedekleme (SQL Server)](#yedekleme-sql-server)
- [Genişletilmiş geçmiş (__SmartMigratorHistory)](#genişletilmiş-geçmiş-__smartmigratorhistory)
- [Geri dönüş (RESTORE komutu)](#geri-dönüş-restore-komutu)
- [Dry-run ve önizleme](#dry-run-ve-önizleme)
- [Yıkıcı değişiklik uyarıları](#yıkıcı-değişiklik-uyarıları)
- [Hook'lar (seed vb.)](#hooklar-seed-vb)
- [Durum endpoint'i ve health check](#durum-endpointi-ve-health-check)
- [Canlı ortam (Production) önerisi](#canlı-ortam-production-önerisi)
- [Araç scriptleri (tools/)](#araç-scriptleri-tools)
- [Loglama ve Serilog](#loglama-ve-serilog)
- [Genişletme (PostgreSQL vb.)](#genişletme-postgresql-vb)
- [Geliştirme ve testler](#geliştirme-ve-testler)
- [Sorun giderme](#sorun-giderme)

## Özellikler

- **Ortam koruması:** Yalnızca izin verilen ortamlarda (ör. Development, Staging) otomatik migration.
- **Migration öncesi yedek:** SQL Server için `BACKUP DATABASE ... WITH INIT, CHECKSUM, COPY_ONLY`.
  Yedek alınamazsa migration **uygulanmaz**. Migration başarısız olursa kullanıma hazır **RESTORE komutu**
  loglanır (otomatik geri yükleme yapılmaz).
- **Yıkıcı değişiklik tespiti:** `DropColumn`, `DropTable`, kolon daraltma, NULL → zorunlu, ham SQL'de
  `DROP/DELETE/TRUNCATE` gibi işlemler için uyarı.
- **Hook'lar:** Migration öncesi/sonrası özel işlemler (seed, önbellek temizleme...), sıralanabilir.
- **Rapor:** Uygulanan/bekleyen migration'lar, uyarılar, yedek yolu, süre, hata.
- **Dry-run ve önizleme:** Migration uygulamadan çalışacak SQL'i ve uyarıları görün (`DryRun` ayarı,
  `PreviewAsync()`, endpoint'te `?preview=true`).
- **Genişletilmiş geçmiş:** Her çalıştırma (kim, hangi makine, ortam, süre, yedek, hata) ayrı bir
  `__SmartMigratorHistory` tablosuna yazılır; kullanıcının EF modeline dokunulmaz.
- **ASP.NET Core:** JSON durum endpoint'i ve bekleyen migration health check'i.
- **Loglama:** `ILogger` ile Türkçe, yapılandırılmış loglar (Serilog ile de çalışır).
- **Çoklu DbContext** desteği, **sağlayıcıdan bağımsız** çekirdek.

## Paketler

| Paket | İçerik | Bağımlılık |
|---|---|---|
| `SmartMigrator.Core` | Ayarlar, sözleşmeler, `MigrationRunner`, yıkıcı değişiklik dedektörü, DI | Yalnızca EF Core Relational (ASP.NET'e bağlı **değil**) |
| `SmartMigrator.SqlServer` | `SqlServerBackupProvider`, `.UseSqlServerBackup()`, `.UseSqlServerHistory()` | Core + EF Core SqlServer |
| `SmartMigrator.AspNetCore` | `RunMigrationsAsync<T>()`, `MapMigrationStatus()`, health check | Core + ASP.NET Core |

Worker Service / konsol uygulamalarında yalnızca `Core` (+ `SqlServer`) yeterlidir.

## Kurulum

Paketler yerel bir NuGet klasöründen dağıtılır.

**1) Paketleri üretin** (bu repoda, bir kez):

```powershell
./tools/paketle.ps1                 # varsayılan çıktı: C:\NuGetYerel
```

**2) Klasörü NuGet kaynağı olarak ekleyin** (makine başına bir kez):

```powershell
dotnet nuget add source "C:\NuGetYerel" --name NuGetYerel
```

Visual Studio'da: *Tools → Options → NuGet Package Manager → Package Sources → +* ile de eklenebilir.

**3) Kullanacağınız projeye paketleri ekleyin:**

```powershell
dotnet add package SmartMigrator.AspNetCore
dotnet add package SmartMigrator.SqlServer
```

## Hızlı başlangıç

`Program.cs`:

```csharp
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services
    .AddSmartMigrator<AppDbContext>(builder.Configuration)  // "SmartMigrator" bölümünü okur
    .UseSqlServerBackup()                                   // migration öncesi .bak
    .UseSqlServerHistory()                                  // __SmartMigratorHistory tablosu (isteğe bağlı)
    .AddHook<SeedHook>();                                   // isteğe bağlı

builder.Services.AddHealthChecks()
    .AddPendingMigrationsCheck<AppDbContext>();             // isteğe bağlı

var app = builder.Build();

await app.RunMigrationsAsync<AppDbContext>();               // app.Run()'dan ÖNCE

app.MapMigrationStatus("/api/sistem/migrations").RequireAuthorization("Admin");
app.MapHealthChecks("/health");

app.Run();
```

Ek `using` gerekmez; uzantı metotları standart `Microsoft.*` namespace'lerindedir.
Çalışan bir örnek için [`samples/SmartMigrator.Sample.Api`](samples/SmartMigrator.Sample.Api) projesine bakın.

## Ayarlar (appsettings)

```json
"SmartMigrator": {
  "AutoMigrate": true,
  "BackupBeforeMigrate": true,
  "BackupFolder": "C:\\SqlYedekler",
  "AllowedEnvironments": [ "Development", "Staging" ],
  "FailOnError": true,
  "CommandTimeoutSeconds": 300,
  "DryRun": false,
  "HistoryTableName": "__SmartMigratorHistory"
}
```

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `AutoMigrate` | `true` | Kapalıysa açılışta hiçbir şey yapılmaz (yalnızca loglanır). |
| `BackupBeforeMigrate` | `false` | Bekleyen migration varsa ve veritabanı mevcutsa önce yedek alınır. Yedek sağlayıcısı (ör. `.UseSqlServerBackup()`) gerekir. |
| `BackupFolder` | — | Yedek klasörü. **SQL Server sunucusunun** dosya sistemindeki yoldur (bkz. [Yedekleme](#yedekleme-sql-server)). `BackupBeforeMigrate` açıkken zorunludur. |
| `AllowedEnvironments` | `["Development"]` | Otomatik migration'a izin verilen ortamlar (`ASPNETCORE_ENVIRONMENT` / `DOTNET_ENVIRONMENT`). Büyük/küçük harf duyarsız. Boş liste = hiçbir ortam. |
| `FailOnError` | `true` | Hata olursa `MigrationFailedException` fırlatılır ve uygulama **başlamaz**. `false` ise hata loglanır/raporlanır, uygulama çalışmaya devam eder. |
| `CommandTimeoutSeconds` | `300` | Yedek ve migration komutlarının zaman aşımı (saniye). |
| `DryRun` | `false` | Açıkken migration **uygulanmaz**: bekleyenler, uyarılar ve çalışacak SQL hesaplanıp loglanır; yedek alınmaz, hook'lar çalışmaz, geçmişe yazılmaz. AutoMigrate ve ortam koruması yine geçerlidir. Bkz. [Dry-run](#dry-run-ve-önizleme). |
| `HistoryTableName` | `__SmartMigratorHistory` | Geçmiş tablosunun adı: `Tablo` ya da `Sema.Tablo` (şema önceden var olmalı). Yalnızca `.UseSqlServerHistory()` ile kullanılır. |

Ayarlar açılışta doğrulanır (ör. `BackupBeforeMigrate` açık ama `BackupFolder` boşsa uygulama başlamaz).
Kodla ayarlamak için: `.AddSmartMigrator<AppDbContext>(builder.Configuration).Configure(o => o.FailOnError = false)`
veya tamamen kodla `.AddSmartMigrator<AppDbContext>(o => { ... })`.

## Nasıl çalışır?

`RunMigrationsAsync<T>()` şu adımları izler; her adım loglanır:

1. `AutoMigrate` kapalıysa → logla ve çık.
2. Ortam `AllowedEnvironments` içinde değilse → logla ve çık.
3. Bekleyen migration'ları al; yoksa → "veritabanı güncel" logla ve çık.
4. Bekleyen migration'larda yıkıcı değişiklik varsa → uyarı logla.
   `DryRun` açıksa → çalışacak SQL'i üret, logla ve çık (aşağıdaki adımlar atlanır).
5. `BackupBeforeMigrate` açıksa ve veritabanı varsa → yedek al (başarısızsa dur).
6. Hook'ların `OnBeforeMigrateAsync`'i.
7. `CommandTimeout`'u ayarla, `MigrateAsync` çalıştır.
8. Hook'ların `OnAfterMigrateAsync`'i.
9. Süreyi ölç, (varsa) geçmiş tablosuna yaz, `MigrationReport` dön; hata varsa `FailOnError`'a göre fırlat ya da raporla.

```csharp
public sealed record MigrationReport(
    IReadOnlyList<string> Applied,            // veritabanındaki tüm uygulanmış migration'lar
    IReadOnlyList<string> Pending,            // hâlâ bekleyenler
    IReadOnlyList<string> DestructiveWarnings,
    string? BackupPath,
    TimeSpan Duration,
    bool Success,
    string? Error)
{
    public IReadOnlyList<string> AppliedThisRun { get; init; }  // bu çalıştırmada uygulananlar
    public string? SkippedReason { get; init; }                 // atlandıysa nedeni
    public bool IsDryRun { get; init; }                         // dry-run/önizleme: veritabanı değişmedi
    public string? GeneratedSql { get; init; }                  // dry-run/önizlemede çalışacak SQL
    public string? RestoreCommand { get; init; }                // yedek alındıysa: geri dönüş komutu
}
```

Birden çok uygulama örneği aynı anda açılırsa EF Core 9+ veritabanı düzeyinde kilit (`__EFMigrationsLock`)
kullanarak migration'ların bir kez uygulanmasını sağlar.

Runner'ı doğrudan da kullanabilirsiniz: `IMigrationRunner<AppDbContext>` (scoped) →
`GetStatusAsync()` (salt okunur), `PreviewAsync()` (salt okunur, SQL üretir), `RunAsync()`, `GetHistoryAsync(n)`.

## Yedekleme (SQL Server)

```csharp
.UseSqlServerBackup(o =>
{
    o.CopyOnly = true;              // varsayılan: DBA'nın yedek zincirini bozmaz
    o.Compression = false;          // Express/LocalDB desteklemez
    o.Verify = false;               // true: RESTORE VERIFYONLY ile doğrula
    o.CreateFolderIfMissing = true; // xp_create_subdir (sysadmin gerekir; olmazsa yine denenir)
    o.FileNameFormat = "{database}_{timestamp}_premigration.bak";
});
```

> **Önemli:** `BACKUP DATABASE` komutunu SQL Server **kendisi** çalıştırır. Bu yüzden `BackupFolder`
> uygulamanın değil, **SQL Server'ın çalıştığı makinenin** yoludur ve **SQL Server hizmet hesabının**
> o klasöre yazma izni olmalıdır.
>
> - **LocalDB:** Sizin kullanıcı hesabınızla çalışır; ek ayar gerekmez.
> - **Tam SQL Server (Windows):** Hizmet hesabı genellikle `NT Service\MSSQLSERVER`'dır; klasöre izin verin.
> - **Uzak sunucu:** Yol sunucudaki bir yol (ör. `D:\Yedekler`) ya da sunucunun erişebildiği bir UNC paylaşımıdır.
> - **Linux/Docker SQL Server:** ör. `/var/opt/mssql/backup`.

Veritabanı henüz yoksa (ilk kurulum) yedek atlanır.

## Geri dönüş (RESTORE komutu)

SmartMigrator **otomatik geri yükleme yapmaz** (canlıda başka kullanıcıların verisini silebilir). Bunun yerine
yedek alındığında kullanıma hazır bir komut üretir:

- `MigrationReport.RestoreCommand`'da (başarılı ya da başarısız her çalıştırmada, yedek alındıysa),
- geçmiş tablosunun `RestoreCommand` kolonunda,
- durum endpoint'inde `lastRun.restoreCommand` ve `history[].restoreCommand` alanlarında,
- migration **başarısız** olursa **Error** seviyesinde logda:

```
fail: [AppDbContext] Migration başarısız oldu ancak öncesinde yedek alındı (C:\SqlYedekler\Uygulama_20261214_083909_908_premigration.bak).
      Geri dönmek için aşağıdaki komutu SQL Server Management Studio'da çalıştırın:
      USE [master];
      ALTER DATABASE [Uygulama] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
      RESTORE DATABASE [Uygulama] FROM DISK = N'C:\SqlYedekler\Uygulama_20261214_083909_908_premigration.bak' WITH REPLACE;
      ALTER DATABASE [Uygulama] SET MULTI_USER;
```

> **Dikkat:** Komut çalıştırıldığında veritabanına bağlı **tüm oturumlar kesilir** (`ROLLBACK IMMEDIATE`) ve yedekten
> sonra yazılan **tüm veriler kaybolur**. Önce uygulamayı durdurun; komutu `sysadmin`/`dbcreator` yetkili bir
> kullanıcıyla çalıştırın. RESTORE başarısız olursa veritabanı `SINGLE_USER` kalabilir:
> `ALTER DATABASE [Uygulama] SET MULTI_USER;` ile açın.

Veritabanı adı `QUOTENAME` mantığıyla (`]` → `]]`), yol `N'...'` sabiti olarak (`'` → `''`) kaçışlanır.
Kendi yedek sağlayıcınızda `IDatabaseBackupProvider.BuildRestoreCommand(databaseName, backupPath)` metodunu
uygulayarak (varsayılanı `null`) aynı özelliği sağlayabilirsiniz.

## Dry-run ve önizleme

**Dry-run modu** ile uygulama açılışında migration'lar uygulanmaz; yalnızca ne yapılacağı raporlanır.
Yeni bir sürümü Staging/Production'a almadan önce SQL'i görmek için idealdir.

```json
"SmartMigrator": { "DryRun": true }
```

veya ortam değişkeniyle (kod değişikliği olmadan): `SmartMigrator__DryRun=true`

```
warn: [AppDbContext] DRY-RUN: 2 bekleyen migration UYGULANMADI (yedek alınmadı, hook'lar çalışmadı). Üretilen SQL 837 karakter.
info: [AppDbContext] DRY-RUN SQL:
      ALTER TABLE [Products] DROP COLUMN [Description];
      ...
```

DryRun açıkken:

- Migration uygulanmaz, yedek alınmaz, hook'lar çalışmaz, geçmiş tablosuna yazılmaz — **veritabanı hiç değişmez**
  (veritabanı yoksa oluşturulmaz).
- Bekleyen migration'lar, yıkıcı değişiklik uyarıları ve SQL hesaplanır; rapor `IsDryRun = true`, `GeneratedSql` doludur.
- SQL, son uygulanan migration'dan son bekleyene kadar `IMigrator.GenerateScript(...)` ile üretilir
  (veritabanı yoksa en baştan; `CREATE DATABASE` içermez).
- AutoMigrate ve ortam koruması yine geçerlidir (izin verilmeyen ortamda dry-run da atlanır).

**Önizleme (ayarlardan bağımsız):** `PreviewAsync()` AutoMigrate/ortam/DryRun ayarlarına bakmadan aynı raporu üretir;
örneğin Production'da bile güvenle çağrılabilir:

```csharp
var runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner<AppDbContext>>();
var onizleme = await runner.PreviewAsync();
Console.WriteLine(onizleme.GeneratedSql);
```

Endpoint'te: `GET /api/sistem/migrations?preview=true` → her context için `pending`, `destructiveWarnings`,
`generatedSql`. Önizleme "son çalıştırma" (`lastRun`) olarak kaydedilmez.

## Genişletilmiş geçmiş (__SmartMigratorHistory)

EF'in `__EFMigrationsHistory` tablosu yalnızca `MigrationId` ve `ProductVersion` tutar. `.UseSqlServerHistory()`
ile her çalıştırma ayrıca kendi tablomuza yazılır:

| Kolon | Tip | Açıklama |
|---|---|---|
| `Id` | int, identity, PK | |
| `MigrationIds` | nvarchar(max) | Bu çalıştırmada uygulanan migration'lar (virgülle ayrılmış) |
| `AppliedAtUtc` | datetime2 | Bitiş zamanı (UTC) |
| `AppliedBy` | nvarchar(256) | `Environment.UserName` (IIS'te uygulama havuzu kimliği) |
| `MachineName` | nvarchar(256) | `Environment.MachineName` |
| `EnvironmentName` | nvarchar(64) | Development, Staging... |
| `DurationMs` | bigint | Süre |
| `BackupPath` | nvarchar(1024), null | Alınan yedek |
| `Success` | bit | |
| `Error` | nvarchar(max), null | Hata mesajı |
| `LibraryVersion` | nvarchar(32) | SmartMigrator sürümü |
| `RestoreCommand` | nvarchar(max), null | Yedek alındıysa geri dönüş komutu (bkz. [Geri dönüş](#geri-dönüş-restore-komutu)) |

```csharp
builder.Services
    .AddSmartMigrator<AppDbContext>(builder.Configuration)
    .UseSqlServerBackup()
    .UseSqlServerHistory();
```

- Kolon eksikse (ör. `RestoreCommand` öncesi oluşturulmuş eski tablo) ilk yazmada otomatik eklenir.
- Tablo **kullanıcının DbContext modeline eklenmez** ve migration'larınızı kirletmez; ilk kayıtta
  `IF OBJECT_ID(...) IS NULL CREATE TABLE ...` ile oluşturulur. Uygulama kullanıcısının `CREATE TABLE` yetkisi olmalıdır
  (ya da tabloyu DBA önceden oluşturabilir).
- **Başarılı ve başarısız** çalıştırmalar kaydedilir. Veritabanı zaten güncelse veya migration atlandıysa
  (AutoMigrate kapalı, ortam izinli değil) kayıt yazılmaz.
- Geçmişe yazılamaması (ör. yetki yok, veritabanı hiç oluşturulamadı) migration sonucunu değiştirmez; uyarı loglanır.
- Kod içinden: `IMigrationRunner<AppDbContext>.GetHistoryAsync(20)`. Durum endpoint'i son 20 kaydı `history` alanında döner.
- Başka bir veritabanı için `IMigrationHistoryStore` uygulayıp `.UseHistoryStore<T>()` ile takın.

```sql
SELECT TOP 20 * FROM [__SmartMigratorHistory] ORDER BY Id DESC;
```

## Yıkıcı değişiklik uyarıları

Bekleyen migration'ların `Up()` işlemleri derlenmiş assembly'den okunarak (veritabanına bağlanmadan) incelenir:

| Tespit | Örnek |
|---|---|
| `DropTable`, `DropColumn`, `DropSchema`, `DropSequence`, `DeleteData` | Tablo/kolon/veri silinmesi |
| Kolon tipi değişimi veya daraltma | `nvarchar(max)` → `nvarchar(20)` (genişletme uyarı vermez) |
| NULL → zorunlu | Mevcut NULL'lar varsayılanla değişir ya da işlem hata verir |
| Ham SQL | `migrationBuilder.Sql("DELETE FROM ...")`, `DROP`, `TRUNCATE` |

```
warn: [AppDbContext] YIKICI DEĞİŞİKLİK: 20261214_StokKaldir: Products.Stock kolonu ve verisi silinecek (DropColumn).
warn: [AppDbContext] 1 yıkıcı değişiklik bulundu. Yedeğiniz olduğundan emin olun!
```

Uyarılar migration'ı **engellemez**; raporda `DestructiveWarnings` olarak da yer alır.
Kendi kurallarınız için `IDestructiveChangeDetector` uygulayıp `.UseDestructiveChangeDetector<T>()` ile takın.

## Hook'lar (seed vb.)

```csharp
public sealed class SeedHook(ILogger<SeedHook> logger) : IMigrationHook<AppDbContext>
{
    public int Order => 0; // isteğe bağlı; küçük olan önce çalışır

    public Task OnBeforeMigrateAsync(AppDbContext db, IReadOnlyList<string> pending, CancellationToken ct)
        => Task.CompletedTask;

    public async Task OnAfterMigrateAsync(AppDbContext db, MigrationReport report, CancellationToken ct)
    {
        if (!await db.Products.AnyAsync(ct))
        {
            db.Products.Add(new Product { Name = "İlk ürün" });
            await db.SaveChangesAsync(ct);
        }
    }
}

// Kayıt:
.AddHook<SeedHook>()
```

- Hook'lar DI kapsamından çözülür; yapıcıda istediğiniz servisi alabilirsiniz.
- Hook'lar **yalnızca bu çalıştırmada migration uygulandığında** çalışır (veritabanı güncelse veya migration
  atlandıysa çalışmaz).
- Hook hatası `MigrationHookException` olarak raporlanır; mesaj, migration'ların uygulanıp uygulanmadığını söyler
  (ör. *"Migration'lar uygulandı ancak 'SeedHook.OnAfterMigrateAsync' başarısız oldu: ..."*).

## Durum endpoint'i ve health check

`app.MapMigrationStatus("/api/sistem/migrations")` kayıtlı **tüm** DbContext'lerin durumunu döner
(salt okunurdur, migration çalıştırmaz). Tek context için: `app.MapMigrationStatus<AppDbContext>("/...")`.

```json
{
  "environment": "Development",
  "checkedAt": "2026-12-14T08:00:47.78+00:00",
  "contexts": [{
    "context": "AppDbContext",
    "success": true,
    "error": null,
    "hasPending": false,
    "applied": ["20261214071716_InitialCreate", "20261214075128_AddProductStock"],
    "pending": [],
    "lastRun": {
      "finishedAt": "2026-12-14T08:00:37.76+00:00",
      "success": true,
      "skippedReason": null,
      "appliedThisRun": ["20261214075128_AddProductStock"],
      "destructiveWarnings": [],
      "backupPath": "C:\\SqlYedekler\\Uygulama_20261214_080037_412_premigration.bak",
      "restoreCommand": "USE [master];\r\nALTER DATABASE [Uygulama] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;\r\n...",
      "durationMs": 962.7
    },
    "history": [{
      "id": 2,
      "migrationIds": ["20261214075128_AddProductStock"],
      "appliedAtUtc": "2026-12-14T08:00:37.71",
      "appliedBy": "IIS APPPOOL\\Uygulama",
      "machineName": "WEB01",
      "environmentName": "Staging",
      "durationMs": 963,
      "backupPath": "C:\\SqlYedekler\\Uygulama_20261214_080037_412_premigration.bak",
      "success": true,
      "error": null,
      "libraryVersion": "1.1.0"
    }]
  }]
}
```

`?preview=true` ile çalışacak SQL'i döner (bkz. [Dry-run ve önizleme](#dry-run-ve-önizleme)).
Durum okunamazsa (ör. veritabanına ulaşılamıyorsa) `503` döner. Endpoint migration adlarını ve yedek yollarını
gösterdiği için **mutlaka yetkilendirme ekleyin** (`.RequireAuthorization(...)`).

Health check: `AddPendingMigrationsCheck<T>(name, failureStatus, tags)` → bekleyen migration yoksa `Healthy`,
varsa `Degraded` (değiştirilebilir), veritabanına ulaşılamıyorsa `Unhealthy`.

## Canlı ortam (Production) önerisi

Varsayılan ayarlarda Production'da otomatik migration **çalışmaz**. Canlıda önerilen yol:

1. `./tools/migration-bundle.ps1` ile `efbundle.exe` üretin.
2. Yayın sırasında **yedek alın**, ardından `efbundle.exe --connection "..."` çalıştırın.
3. Uygulamada `AutoMigrate` açık kalabilir: Production izinli olmadığı için yalnızca loglar;
   health check ve durum endpoint'i bekleyen migration'ı göstermeye devam eder.

Production'da da otomatik migration istiyorsanız `AllowedEnvironments`'a ekleyin ve
`BackupBeforeMigrate: true` kullanın.

## Araç scriptleri (tools/)

PowerShell 7+ (`pwsh`) ile çalışır; Windows PowerShell 5.1 desteklenmez. Repo kökünden çalıştırın.
Varsayılan proje örnek API'dir; kendi projeniz için `-Proje`, `-BaslangicProjesi`, `-Context` verin.

| Script | Ne yapar |
|---|---|
| `migration-ekle.ps1 <Ad>` | `migrations add` + yeni migration'ın idempotent SQL'ini `artifacts/sql/` altına üretir + Up() içinde `DropColumn/DropTable/AlterColumn/Sql(DELETE...)` vb. için uyarır. `-YikiciIseHataVer` ile 2 koduyla çıkar. |
| `migration-kontrol.ps1` | `migrations has-pending-model-changes`: modelde migration'a dönüştürülmemiş değişiklik varsa 1 koduyla çıkar (CI için). `-Liste` ile mevcut migration'ları da gösterir. |
| `migration-bundle.ps1` | Canlı için tek dosyalık `efbundle.exe` üretir (`-Runtime win-x64` varsayılan; `linux-x64` vb.). |
| `paketle.ps1` | Testleri çalıştırır ve `dotnet pack -c Release -o C:\NuGetYerel` ile paketleri üretir (`-Surum 1.1.0`, `-TestleriAtla`). |

```powershell
./tools/migration-ekle.ps1 MusteriTelefonEkle
./tools/migration-ekle.ps1 KolonSil -Proje src/Uygulama.Data -BaslangicProjesi src/Uygulama.Api -Context AppDbContext
./tools/migration-kontrol.ps1
./tools/migration-bundle.ps1 -Runtime linux-x64
./tools/paketle.ps1 -Surum 1.0.1
```

Scriptler gerekli `dotnet-ef` sürümünü repodaki `dotnet-tools.json`'dan otomatik geri yükler.

## Loglama ve Serilog

Tüm loglar `Microsoft.Extensions.Logging` üzerinden yazılır (kategori: `SmartMigrator.Services.MigrationRunner`,
olay kimlikleri 1000–1016 ve 1100–1101). Serilog kullanan projelerde `builder.Host.UseSerilog()` yeterlidir;
alanlar (`Context`, `Pending`, `ElapsedMs`, `Path`...) yapılandırılmış özellik olarak gelir.

Ayrıntı düzeyini ayarlamak için:

```json
"Logging": { "LogLevel": { "SmartMigrator": "Information" } }
```

## Genişletme (PostgreSQL vb.)

Çekirdek sağlayıcıdan bağımsızdır. Başka bir veritabanı için yalnızca yedek sağlayıcısı yazmanız gerekir:

```csharp
public sealed class PostgresBackupProvider : IDatabaseBackupProvider
{
    public bool CanBackup(DbContext context) => context.Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL";

    public async Task<string> BackupAsync(DbContext context, string folder, CancellationToken ct = default)
    {
        // ör. pg_dump çalıştırıp dosya yolunu dönün
    }
}

// Kayıt:
.UseBackupProvider<PostgresBackupProvider>()
```

Diğer genişletme noktaları: `IMigrationHistoryStore` (`.UseHistoryStore<T>()`), `IMigrationHook<T>`,
`IDestructiveChangeDetector`, `IMigrationReportStore`.

## Geliştirme ve testler

Gereksinimler: .NET 10 SDK, Visual Studio 2026 (veya `dotnet` CLI), LocalDB
(Visual Studio Installer → "ASP.NET and web development" iş yükü veya "SQL Server Express LocalDB" bileşeni).

```powershell
dotnet build
dotnet test
```

Entegrasyon testleri her test için `SmartMigratorTest_<guid>` adlı geçici bir veritabanı oluşturur ve test
sonunda siler (yarıda kalan koşulardan kalanlar 2 saat sonra otomatik temizlenir). SQL Server'a ulaşılamazsa
bu testler **hata değil "atlandı" (Skipped)** olarak görünür.

| Ortam değişkeni | Varsayılan | Açıklama |
|---|---|---|
| `SMARTMIGRATOR_TEST_SQLSERVER` | `Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True` | Test sunucusu (veritabanı adı olmadan). |
| `SMARTMIGRATOR_TEST_BACKUPFOLDER` | `%TEMP%\SmartMigratorTests` | Test yedeklerinin klasörü (sunucu tarafı). |

Docker'daki SQL Server ile:

```powershell
$env:SMARTMIGRATOR_TEST_SQLSERVER = "Server=localhost,1433;User ID=sa;Password=<parola>;TrustServerCertificate=True"
$env:SMARTMIGRATOR_TEST_BACKUPFOLDER = "/var/opt/mssql/backup"
dotnet test
```

### Solution yapısı

```
src/SmartMigrator.Core          Ayarlar, sözleşmeler, runner, dedektör, DI
src/SmartMigrator.SqlServer     SQL Server yedek sağlayıcısı
src/SmartMigrator.AspNetCore    RunMigrationsAsync, MapMigrationStatus, health check
samples/SmartMigrator.Sample.Api  Örnek Web API (seed hook, demo yetkilendirme)
tests/SmartMigrator.Tests       xUnit v3 birim + entegrasyon testleri
tools/                          PowerShell yardımcı scriptleri
```

## Sorun giderme

| Belirti | Çözüm |
|---|---|
| Testlerin çoğu "Skipped" | LocalDB kurulu değil ya da başlamıyor. `sqllocaldb info` ile kontrol edin; Visual Studio Installer'dan "SQL Server Express LocalDB" ekleyin. |
| `BackupBeforeMigrate açık ancak ... yedek sağlayıcısı yok` | `.UseSqlServerBackup()` ekleyin ya da `BackupBeforeMigrate: false` yapın. |
| `Cannot open backup device ... Operating system error 5 (Access is denied)` | SQL Server hizmet hesabının `BackupFolder`'a yazma izni yok. |
| `Operating system error 3 (The system cannot find the path specified)` | Klasör sunucuda yok ve oluşturulamadı; elle oluşturun. |
| `The model for context ... has pending changes` | Modeli değiştirip migration eklemediniz: `./tools/migration-ekle.ps1 <Ad>`. CI'da `migration-kontrol.ps1` bunu yakalar. |
| `Geçmiş kaydı yazılamadı` uyarısı | Uygulama kullanıcısının geçmiş tablosunu oluşturma/yazma yetkisi yok; tabloyu DBA'ya önceden oluşturtun ya da yetki verin. |
| `'Production' ortamında otomatik migration'a izin yok` | Beklenen davranış; bkz. [Canlı ortam önerisi](#canlı-ortam-production-önerisi). |
| Endpoint `401/403` | `.RequireAuthorization("Admin")` politikasına uygun kullanıcıyla çağırın. Örnek API'de `X-Demo-Rol: Admin` başlığı (yalnızca demo). |

## Lisans

MIT
