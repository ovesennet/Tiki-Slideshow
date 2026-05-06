# build.ps1 - Build TIKI Slideshow Viewer with z88dk
#
# Usage:
#   .\build.ps1              Build slides.com
#   .\build.ps1 -Clean       Clean build outputs first
#   .\build.ps1 -Verbose     Show full compiler output

param(
    [switch]$Clean,
    [switch]$Verbose
)

# === Configuration ===
$ProjectRoot = $PSScriptRoot
$SrcDir      = "$ProjectRoot\tiki\src"
$BuildDir    = "$ProjectRoot\tiki\build"
$OutputName  = "slides"

# Ensure z88dk environment
if (-not $env:ZCCCFG) {
    $env:ZCCCFG = "C:\z88dk\lib\config"
}
if ($env:PATH -notlike "*z88dk*") {
    $env:PATH = "C:\z88dk\bin;$env:PATH"
}

# Verify zcc is available
$zcc = Get-Command zcc.exe -ErrorAction SilentlyContinue
if (-not $zcc) {
    Write-Host "ERROR: zcc not found. Is z88dk installed at C:\z88dk?" -ForegroundColor Red
    exit 1
}

# Create build dir
if (-not (Test-Path $BuildDir)) {
    New-Item -ItemType Directory -Path $BuildDir | Out-Null
}

# Clean
if ($Clean) {
    Write-Host "Cleaning build directory..." -ForegroundColor Yellow
    Remove-Item "$BuildDir\*" -Force -ErrorAction SilentlyContinue
}

Write-Host ""
Write-Host "=== TIKI Slideshow Viewer Build ===" -ForegroundColor Cyan
Write-Host ""

# -- Full game build --
Write-Host "Building slides..." -ForegroundColor White

# Collect C source files
$cFiles = @(
    "$SrcDir\slides.c"
)

# Verify all source files exist
foreach ($f in $cFiles) {
    if (-not (Test-Path $f)) {
        Write-Host "  ERROR: Source file not found: $f" -ForegroundColor Red
        exit 1
    }
}

$sourceList = ($cFiles | ForEach-Object { "`"$_`"" }) -join " "

# Build command:
#   +cpm                    Target CP/M
#   -subtype=tiki100_400k   Tiki-100 400K disk format (also links -ltiki100)
#   -startup=0              Minimal CRT startup
#   -clib=default           Default C library
#   -compiler=sccz80        Use sccz80 compiler (more forgiving; use sdcc for optimized builds)
#   -create-app             Generate .dsk disk image too
#   -m                      Generate map file
#   -s                      Generate symbol file
#   -I                      Include path for our headers

$cmd = "zcc +cpm -subtype=tiki100_400k -startup=0 -clib=default -compiler=sccz80 -Cz--container=raw -I`"$SrcDir`" -o `"$BuildDir\$OutputName`" $sourceList -create-app -m -s"

Write-Host "  $cmd" -ForegroundColor DarkGray

$result = Invoke-Expression "$cmd 2>&1" | Out-String
if ($Verbose -or $LASTEXITCODE -ne 0) { Write-Host $result }

if (Test-Path "$BuildDir\$OutputName.com") {
    $sz = (Get-Item "$BuildDir\$OutputName.com").Length
    Write-Host "  OK: $OutputName.com ($sz bytes)" -ForegroundColor Green

    if (Test-Path "$BuildDir\$OutputName.map") {
        Write-Host "  Map: $BuildDir\$OutputName.map" -ForegroundColor DarkGray
    }
} else {
    Write-Host "  FAILED - .com not produced" -ForegroundColor Red
    if (-not $Verbose) { Write-Host $result }
    exit 1
}

Write-Host ""
Write-Host "Done with Z80 build!" -ForegroundColor Green

# === Build Windows App ===
Write-Host ""
Write-Host "=== Windows App Build ===" -ForegroundColor Cyan
Write-Host ""

$slnPath = "$ProjectRoot\src\ImageViewer\ImageViewer.csproj"
$publishDir = "$ProjectRoot\tiki\build\win"

Write-Host "Publishing ImageViewer..." -ForegroundColor White
$dotnetCmd = "dotnet publish `"$slnPath`" -c Release -r win-x64 --self-contained true -o `"$publishDir`" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true"
Write-Host "  $dotnetCmd" -ForegroundColor DarkGray

$dotnetResult = Invoke-Expression "$dotnetCmd 2>&1" | Out-String
if ($Verbose -or $LASTEXITCODE -ne 0) { Write-Host $dotnetResult }

if (Test-Path "$publishDir\ImageViewer.exe") {
    $sz = (Get-Item "$publishDir\ImageViewer.exe").Length
    Write-Host "  OK: ImageViewer.exe ($sz bytes)" -ForegroundColor Green
} else {
    Write-Host "  FAILED - ImageViewer.exe not produced" -ForegroundColor Red
    if (-not $Verbose) { Write-Host $dotnetResult }
    exit 1
}

Write-Host ""
Write-Host "Done!" -ForegroundColor Green
