# SmartMigrator araç scriptlerinin ortak yardımcıları. Doğrudan çalıştırılmaz; diğer scriptler dot-source eder.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Repo kökü (tools klasörünün bir üstü)
$script:RepoKoku = Split-Path -Parent $PSScriptRoot

function Write-Baslik([string]$Metin) {
    Write-Host ''
    Write-Host "==> $Metin" -ForegroundColor Cyan
}

function Write-Uyari([string]$Metin) { Write-Host "UYARI: $Metin" -ForegroundColor Yellow }
function Write-Basari([string]$Metin) { Write-Host $Metin -ForegroundColor Green }

# Yolu repo köküne göre çözer (mutlak yol verilirse olduğu gibi döner).
function Resolve-RepoYolu([string]$Yol) {
    if ([System.IO.Path]::IsPathRooted($Yol)) { return $Yol }
    return [System.IO.Path]::GetFullPath((Join-Path $script:RepoKoku $Yol))
}

# dotnet komutunu çalıştırır; hata kodu sıfır değilse durur. -IzinVerilenKodlar ile istisna tanımlanabilir.
function Invoke-Dotnet {
    param(
        [Parameter(Mandatory)][string[]]$Argumanlar,
        [int[]]$IzinVerilenKodlar = @(0),
        [switch]$CiktiyiYakala
    )
    Write-Host "dotnet $($Argumanlar -join ' ')" -ForegroundColor DarkGray
    if ($CiktiyiYakala) {
        $cikti = & dotnet @Argumanlar 2>&1
        $kod = $LASTEXITCODE
    } else {
        & dotnet @Argumanlar
        $kod = $LASTEXITCODE
        $cikti = $null
    }
    if ($IzinVerilenKodlar -notcontains $kod) {
        if ($cikti) { $cikti | ForEach-Object { Write-Host $_ } }
        throw "dotnet komutu $kod koduyla başarısız oldu."
    }
    return [pscustomobject]@{ Kod = $kod; Cikti = $cikti }
}

# dotnet-ef yerel aracını (dotnet-tools.json) geri yükler.
function Initialize-EfAraci {
    Push-Location $script:RepoKoku
    try { Invoke-Dotnet -Argumanlar @('tool', 'restore') -CiktiyiYakala | Out-Null }
    finally { Pop-Location }
}

# Projeleri NuGet'ten geri yükler. `dotnet ef` derlemeyi restore olmadan yaptığı için
# taze bir klonda bu adım olmadan "project.assets.json not found" hatası alınır.
function Restore-Projeler([string]$Proje, [string]$BaslangicProjesi, [string]$Runtime) {
    $yollar = @((Resolve-RepoYolu $Proje))
    if ($BaslangicProjesi) { $yollar += (Resolve-RepoYolu $BaslangicProjesi) }
    foreach ($y in ($yollar | Select-Object -Unique)) {
        $a = @('restore', $y)
        if ($Runtime) { $a += @('--runtime', $Runtime) }   # bundle gibi RID'e özel derlemeler için
        Invoke-Dotnet -Argumanlar $a -CiktiyiYakala | Out-Null
    }
}

# Ortak EF argümanları: proje, başlangıç projesi ve (varsa) context.
function Get-EfArgumanlari([string]$Proje, [string]$BaslangicProjesi, [string]$Context) {
    $a = @('--project', (Resolve-RepoYolu $Proje), '--startup-project', (Resolve-RepoYolu ($BaslangicProjesi ? $BaslangicProjesi : $Proje)))
    if ($Context) { $a += @('--context', $Context) }
    return $a
}
