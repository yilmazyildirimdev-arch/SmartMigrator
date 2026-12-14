<#
.SYNOPSIS
    Model değişiklikleri için migration eklenmiş mi kontrol eder (CI'da kullanmak için).

.DESCRIPTION
    `dotnet ef migrations has-pending-model-changes` çalıştırır. Modelde migration'a
    dönüştürülmemiş değişiklik varsa 1 koduyla çıkar. EF Core 9+ bu durumda
    uygulama açılışında Migrate() sırasında da hata verir; bu yüzden erken yakalamak önemlidir.

.EXAMPLE
    ./tools/migration-kontrol.ps1

.EXAMPLE
    ./tools/migration-kontrol.ps1 -Proje src/Uygulamam.Data -BaslangicProjesi src/Uygulamam.Api -Liste
#>
[CmdletBinding()]
param(
    [string]$Proje = 'samples/SmartMigrator.Sample.Api',
    [string]$BaslangicProjesi,
    [string]$Context,
    # Mevcut migration'ları da listele (veritabanına bağlanmadan).
    [switch]$Liste
)

. (Join-Path $PSScriptRoot '_ortak.ps1')

$ef = Get-EfArgumanlari $Proje $BaslangicProjesi $Context
Initialize-EfAraci
Restore-Projeler $Proje $BaslangicProjesi

if ($Liste) {
    Write-Baslik 'Migration listesi'
    Invoke-Dotnet -Argumanlar (@('ef', 'migrations', 'list', '--no-connect') + $ef) | Out-Null
}

Write-Baslik 'Bekleyen model değişikliği kontrol ediliyor'
$sonuc = Invoke-Dotnet -Argumanlar (@('ef', 'migrations', 'has-pending-model-changes') + $ef) -IzinVerilenKodlar @(0, 1) -CiktiyiYakala
$sonuc.Cikti | Where-Object { $_ -is [string] -and $_ -notmatch '^\s*Build (started|succeeded)' } | ForEach-Object { Write-Host $_ }

if ($sonuc.Kod -eq 0) {
    Write-Basari 'Tamam: model ile migration''lar uyumlu.'
    exit 0
}

Write-Uyari 'Modelde migration''a dönüştürülmemiş değişiklik var. Şunu çalıştırın:'
Write-Host '  ./tools/migration-ekle.ps1 <MigrationAdi>' -ForegroundColor Yellow
exit 1
