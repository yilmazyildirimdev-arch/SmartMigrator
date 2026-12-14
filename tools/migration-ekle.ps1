<#
.SYNOPSIS
    Yeni bir EF Core migration'ı ekler, SQL betiğini üretir ve yıkıcı değişiklikleri uyarır.

.DESCRIPTION
    1) dotnet ef migrations add
    2) Yeni migration'ın SQL'ini (önceki migration'dan itibaren, idempotent) artifacts/sql altına yazar
    3) Migration'ın Up() metodunu ve üretilen SQL'i DropColumn / DropTable / ... için tarar

.EXAMPLE
    ./tools/migration-ekle.ps1 MusteriTelefonEkle

.EXAMPLE
    ./tools/migration-ekle.ps1 KolonSil -Proje src/Uygulamam.Data -BaslangicProjesi src/Uygulamam.Api -Context AppDbContext -YikiciIseHataVer
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidatePattern('^[A-Za-z_][A-Za-z0-9_]*$')]
    [string]$Ad,

    # Migration'ların bulunduğu proje (repo köküne göre ya da mutlak).
    [string]$Proje = 'samples/SmartMigrator.Sample.Api',

    # Başlangıç (startup) projesi; boşsa -Proje kullanılır.
    [string]$BaslangicProjesi,

    # Birden çok DbContext varsa hangisi.
    [string]$Context,

    # Migration dosyalarının proje içindeki klasörü.
    [string]$CiktiKlasoru = 'Data/Migrations',

    # Üretilen SQL betiklerinin klasörü.
    [string]$SqlKlasoru = 'artifacts/sql',

    # Yıkıcı değişiklik bulunursa 2 koduyla çık (CI için).
    [switch]$YikiciIseHataVer
)

. (Join-Path $PSScriptRoot '_ortak.ps1')

$ef = Get-EfArgumanlari $Proje $BaslangicProjesi $Context
Initialize-EfAraci
Restore-Projeler $Proje $BaslangicProjesi

Write-Baslik "Migration ekleniyor: $Ad"
Invoke-Dotnet -Argumanlar (@('ef', 'migrations', 'add', $Ad, '--output-dir', $CiktiKlasoru) + $ef) | Out-Null

# Not: Yeni migration henüz derlenmedi; bu adım derler (--no-build kullanılmaz).
Write-Baslik 'Migration listesi okunuyor'
$liste = Invoke-Dotnet -Argumanlar (@('ef', 'migrations', 'list', '--json', '--no-connect', '--prefix-output') + $ef) -CiktiyiYakala
# --prefix-output ile yalnızca "data:" satırları JSON'dur.
$json = ($liste.Cikti | Where-Object { $_ -is [string] -and $_.StartsWith('data:') } | ForEach-Object { $_.Substring(5).Trim() }) -join "`n"
$migrationlar = @($json | ConvertFrom-Json)
$index = [Array]::FindLastIndex([object[]]$migrationlar, [Predicate[object]] { param($m) $m.name -eq $Ad })
if ($index -lt 0) { throw "Yeni migration listede bulunamadı: $Ad" }
$yeni = $migrationlar[$index].id
$onceki = if ($index -gt 0) { $migrationlar[$index - 1].id } else { '0' }

Write-Baslik "SQL betiği üretiliyor ($onceki → $yeni)"
$sqlDizin = Resolve-RepoYolu $SqlKlasoru
New-Item -ItemType Directory -Force -Path $sqlDizin | Out-Null
$sqlDosyasi = Join-Path $sqlDizin "$yeni.sql"
Invoke-Dotnet -Argumanlar (@('ef', 'migrations', 'script', $onceki, $yeni, '--idempotent', '--no-build', '--output', $sqlDosyasi) + $ef) | Out-Null
Write-Basari "SQL: $sqlDosyasi"

Write-Baslik 'Yıkıcı değişiklikler taranıyor'
$migrationDosyasi = Get-ChildItem -Path (Join-Path (Resolve-RepoYolu $Proje) $CiktiKlasoru) -Filter "$yeni.cs" -Recurse | Select-Object -First 1
if (-not $migrationDosyasi) { throw "Migration dosyası bulunamadı: $yeni.cs" }

# Yalnızca Up() gövdesi taranır (Down() geri alma içindir ve doğal olarak Drop içerir).
$kod = Get-Content -Raw $migrationDosyasi.FullName
$up = [regex]::Match($kod, '(?s)void\s+Up\s*\(.*?(?=(protected|public)\s+override\s+void\s+Down\s*\(|$)').Value

$kurallar = [ordered]@{
    'DropTable'       = 'Tablo ve içindeki TÜM VERİ silinecek'
    'DropColumn'      = 'Kolon ve verisi silinecek'
    'DropSchema'      = 'Şema silinecek'
    'DropSequence'    = 'Sequence silinecek'
    'DeleteData'      = 'Seed verisi silinecek'
    'AlterColumn'     = 'Kolon tipi/uzunluğu/NULL durumu değişiyor; veri kaybı olmadığını kontrol edin'
    'RenameColumn'    = 'Kolon yeniden adlandırılıyor; eski adı kullanan kod/SQL bozulabilir'
    'RenameTable'     = 'Tablo yeniden adlandırılıyor; eski adı kullanan kod/SQL bozulabilir'
}
$uyarilar = [System.Collections.Generic.List[string]]::new()
foreach ($k in $kurallar.Keys) {
    foreach ($m in [regex]::Matches($up, "\.$k(<[^>]*>)?\s*\((?<govde>[^;]*)")) {
        $ad = [regex]::Match($m.Groups['govde'].Value, 'name:\s*"(?<n>[^"]+)"').Groups['n'].Value
        $tablo = [regex]::Match($m.Groups['govde'].Value, 'table:\s*"(?<t>[^"]+)"').Groups['t'].Value
        $hedef = (@($tablo, $ad) | Where-Object { $_ }) -join '.'
        $uyarilar.Add("$k $hedef — $($kurallar[$k])")
    }
}
foreach ($m in [regex]::Matches($up, '\.Sql\s*\(\s*@?"(?<sql>[^"]*)"')) {
    if ($m.Groups['sql'].Value -match '\b(DROP|TRUNCATE|DELETE)\b') {
        $uyarilar.Add("Sql(...) — elle yazılmış SQL '$($Matches[1].ToUpper())' içeriyor: $($m.Groups['sql'].Value)")
    }
}

if ($uyarilar.Count -eq 0) {
    Write-Basari 'Yıkıcı değişiklik bulunamadı.'
} else {
    Write-Uyari "$($uyarilar.Count) olası yıkıcı değişiklik bulundu ($($migrationDosyasi.Name)):"
    $uyarilar | ForEach-Object { Write-Host "  - $_" -ForegroundColor Yellow }
    Write-Host "SQL betiğini gözden geçirin: $sqlDosyasi" -ForegroundColor Yellow
    if ($YikiciIseHataVer) { exit 2 }
}
