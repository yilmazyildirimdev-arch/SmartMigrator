<#
.SYNOPSIS
    SmartMigrator NuGet paketlerini (Release) üretip yerel bir klasöre koyar.

.DESCRIPTION
    Önce testleri çalıştırır (-TestleriAtla ile atlanabilir), ardından
    SmartMigrator.Core / .SqlServer / .AspNetCore paketlerini (.nupkg + .snupkg) üretir.

.EXAMPLE
    ./tools/paketle.ps1

.EXAMPLE
    ./tools/paketle.ps1 -Surum 1.1.0 -Cikti D:\Paketler -TestleriAtla
#>
[CmdletBinding()]
param(
    # Paketlerin yazılacağı klasör (yerel NuGet kaynağı).
    [string]$Cikti = $(if ($IsWindows -or $env:OS -eq 'Windows_NT') { 'C:\NuGetYerel' } else { Join-Path $HOME 'NuGetYerel' }),
    # Paket sürümü; boşsa Directory.Build.props içindeki <Version> kullanılır.
    [string]$Surum,
    [switch]$TestleriAtla
)

. (Join-Path $PSScriptRoot '_ortak.ps1')

$sln = Join-Path $script:RepoKoku 'SmartMigrator.sln'
$surumArg = if ($Surum) { @("-p:Version=$Surum") } else { @() }

if (-not $TestleriAtla) {
    Write-Baslik 'Testler çalıştırılıyor (Release)'
    Invoke-Dotnet -Argumanlar (@('test', $sln, '-c', 'Release') + $surumArg) | Out-Null
}

Write-Baslik "Paketler üretiliyor → $Cikti"
New-Item -ItemType Directory -Force -Path $Cikti | Out-Null
$once = Get-Date
Invoke-Dotnet -Argumanlar (@('pack', $sln, '-c', 'Release', '-o', $Cikti) + $surumArg) | Out-Null

$paketler = Get-ChildItem -Path $Cikti -Filter 'SmartMigrator.*.nupkg' | Where-Object { $_.LastWriteTime -ge $once.AddSeconds(-1) }
if (-not $paketler) { throw 'Paket üretilmedi.' }

Write-Basari "$($paketler.Count) paket üretildi:"
$paketler | Sort-Object Name | ForEach-Object { Write-Host "  $($_.Name)  ($([math]::Round($_.Length / 1KB)) KB)" }

Write-Host ''
Write-Host 'Bu klasörü NuGet kaynağı olarak bir kez ekleyin:' -ForegroundColor Cyan
Write-Host "  dotnet nuget add source `"$Cikti`" --name NuGetYerel"
Write-Host 'Sonra kullanacağınız projede:' -ForegroundColor Cyan
Write-Host '  dotnet add package SmartMigrator.AspNetCore'
Write-Host '  dotnet add package SmartMigrator.SqlServer'
