<#
.SYNOPSIS
    Canlı ortam için migration bundle'ı (efbundle.exe) üretir.

.DESCRIPTION
    Canlıda (Production) otomatik migration yerine, bekleyen migration'ları uygulayan tek
    bir çalıştırılabilir dosya üretir. Sunucuda .NET SDK veya kaynak kod gerekmez.

    ÖNEMLİ: Bundle yedek ALMAZ. Çalıştırmadan önce veritabanının yedeğini alın.

.EXAMPLE
    ./tools/migration-bundle.ps1

.EXAMPLE
    ./tools/migration-bundle.ps1 -Runtime linux-x64 -Proje src/Uygulamam.Data -BaslangicProjesi src/Uygulamam.Api
#>
[CmdletBinding()]
param(
    [string]$Proje = 'samples/SmartMigrator.Sample.Api',
    [string]$BaslangicProjesi,
    [string]$Context,
    # Hedef platform: win-x64, win-arm64, linux-x64, linux-arm64, osx-arm64 ...
    [string]$Runtime = 'win-x64',
    [string]$Cikti = 'artifacts/bundle',
    [string]$Yapilandirma = 'Release',
    # Hedef makinede .NET runtime kuruluysa daha küçük bundle için kullanın.
    [switch]$RuntimeGerektir
)

. (Join-Path $PSScriptRoot '_ortak.ps1')

$ef = Get-EfArgumanlari $Proje $BaslangicProjesi $Context
Initialize-EfAraci
# Not: --target-runtime ile bundle kendi RID restore'unu yapar; burada normal restore yeterli.
Restore-Projeler $Proje $BaslangicProjesi

$dizin = Resolve-RepoYolu $Cikti
New-Item -ItemType Directory -Force -Path $dizin | Out-Null
$dosyaAdi = if ($Runtime -like 'win-*') { 'efbundle.exe' } else { 'efbundle' }
$hedef = Join-Path $dizin $dosyaAdi

$argumanlar = @('ef', 'migrations', 'bundle', '--output', $hedef, '--force',
                '--target-runtime', $Runtime, '--configuration', $Yapilandirma) + $ef
if (-not $RuntimeGerektir) { $argumanlar += '--self-contained' }

Write-Baslik "Migration bundle üretiliyor ($Runtime)"
Invoke-Dotnet -Argumanlar $argumanlar | Out-Null

$boyut = [math]::Round((Get-Item $hedef).Length / 1MB, 1)
Write-Basari "Bundle hazır: $hedef ($boyut MB)"
Write-Host ''
Write-Host 'Kullanım (canlı sunucuda):' -ForegroundColor Cyan
Write-Host "  1) Veritabanının yedeğini alın!"
Write-Host "  2) $dosyaAdi --connection `"Server=...;Database=...;...`""
Write-Host "     (bağlantı verilmezse bundle, başlangıç projesinin appsettings.json'ını kullanır)"
Write-Host "  Belirli bir migration'a kadar: $dosyaAdi <MigrationAdi> --connection `"...`""
