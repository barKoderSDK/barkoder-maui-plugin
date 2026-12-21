<#
.SYNOPSIS
  Builds bktrack.dll (the AR instance tracker, windows-maui\bktrack submodule) for win-x64 and win-arm64 with zig, into
  the plugin's native runtimes (Plugin.Maui.Barkoder\lib\ocr\runtimes\win-*\native), where the plugin package and the
  windows-maui SDK pick it up.

.DESCRIPTION
  zig (https://ziglang.org/download/, the portable zip: no installation) compiles bktrack's C++ with its own clang,
  libc++ (linked in statically) and MinGW-w64 headers. The DLL needs only KERNEL32 and the Universal CRT that every
  Windows 10+ has. Flags as on iOS and Android (-O2 -ffp-contract=off -fno-fast-math, gnu++17) so the tracker gives
  bit-identical answers on every platform; bkt_hypotf.cpp rounds hypotf as Apple's libm does (as on Android).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File build-bktrack.ps1
  powershell -ExecutionPolicy Bypass -File build-bktrack.ps1 -Zig C:\tools\zig\zig.exe -Arch x64
#>
param(
    # zig.exe; default: zig on the PATH, else the newest C:\Users\<you>\zig-x86_64-windows-*\zig.exe
    [string]$Zig,
    [ValidateSet('all', 'x64', 'arm64')]
    [string]$Arch = 'all'
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Resolve-Path (Join-Path $here '..\..')
$src = Join-Path $here '..\bktrack'
$runtimes = Join-Path $repo 'Plugin.Maui.Barkoder\lib\ocr\runtimes'

if (-not (Test-Path (Join-Path $src 'include\bktrack.h'))) {
    throw "bktrack sources not found in $src - run: git submodule update --init windows-maui/bktrack"
}

if (-not $Zig) {
    $onPath = Get-Command zig -ErrorAction SilentlyContinue
    if ($onPath) {
        $Zig = $onPath.Source
    } else {
        $found = Get-ChildItem $env:USERPROFILE -Directory -Filter 'zig-x86_64-windows-*' -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending | Select-Object -First 1
        if ($found) { $Zig = Join-Path $found.FullName 'zig.exe' }
    }
}
if (-not $Zig -or -not (Test-Path $Zig)) { throw 'zig.exe not found: pass -Zig or put zig on the PATH' }
Write-Host "zig $(& $Zig version) ($Zig)"

$sources = @(Get-ChildItem (Join-Path $src 'src') -Filter '*.cpp' | ForEach-Object { $_.FullName })
$sources += Join-Path $here 'bkt_hypotf.cpp'
$version = [regex]::Match((Get-Content (Join-Path $src 'include\bktrack.h') -Raw), '#define BKT_VERSION (\d+)').Groups[1].Value

$targets = @{ 'x64' = 'x86_64-windows-gnu'; 'arm64' = 'aarch64-windows-gnu' }
$archs = if ($Arch -eq 'all') { @('x64', 'arm64') } else { @($Arch) }
foreach ($a in $archs) {
    $outDir = Join-Path $runtimes "win-$a\native"
    New-Item -ItemType Directory -Force $outDir | Out-Null
    $out = Join-Path $outDir 'bktrack.dll'
    Write-Host "bktrack $version -> $out"
    # zig also writes an import library (named after a source file) and debug info next to the DLL: it builds in a
    # folder of its own, and only the DLL is copied to the runtimes, next to the decoder's DLLs
    $work = Join-Path ([System.IO.Path]::GetTempPath()) ("bktrack-build-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force $work | Out-Null
    try {
        $built = Join-Path $work 'bktrack.dll'
        $zigArgs = @('c++', '-target', $targets[$a], '-shared', '-std=gnu++17',
            '-O2', '-ffp-contract=off', '-fno-fast-math',
            '-Wall', '-Wextra', '-Wno-unused-parameter',
            '-I', (Join-Path $src 'include'), '-I', (Join-Path $src 'src')) + $sources +
            @((Join-Path $here 'bktrack.def'), '-o', $built)
        Push-Location $work
        try { & $Zig @zigArgs } finally { Pop-Location }
        if ($LASTEXITCODE -ne 0) { throw "zig failed for $a (exit $LASTEXITCODE)" }
        Copy-Item $built $out -Force
    } finally {
        Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
    }
}
Write-Host 'done'
