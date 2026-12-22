<#
.SYNOPSIS
    Installs the embedded KRAFTON Raon-1-nano runtime and GGUF model directly into
    Assets/StreamingAssets/Raon so Doodle runs Raon LLM out-of-the-box with zero external tools.
#>
param(
    [string]$Quant = "Q4_K_M"
)

$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot
$raonDir = Join-Path $projectRoot "Assets\StreamingAssets\Raon"
$binDir = Join-Path $raonDir "bin"
$modelPath = Join-Path $raonDir "raon-1-nano-$Quant.gguf"

New-Item -ItemType Directory -Force -Path $binDir | Out-Null

# 1. Download GGUF model if missing
if (-not (Test-Path $modelPath)) {
    Write-Host "Pobieranie KRAFTON/Raon-1-nano-gguf ($Quant, ~2 GB)..." -ForegroundColor Cyan
    & curl.exe -L -C - --retry 3 -o $modelPath "https://huggingface.co/KRAFTON/Raon-1-nano-gguf/resolve/main/raon-1-nano-$Quant.gguf"
} else {
    Write-Host "Model GGUF juz istnieje: $modelPath" -ForegroundColor Green
}

# 2. Build KRAFTON llama.cpp (raon-1-nano branch) if llama-server.exe is missing
$serverExe = Join-Path $binDir "llama-server.exe"
if (-not (Test-Path $serverExe)) {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (-not (Test-Path $vswhere)) {
        throw "Visual Studio z narzedziami C++ (MSVC) oraz CMake sa wymagane do zbudowania llama-server dla gałęzi raon-1-nano."
    }
    $vsPath = & $vswhere -latest -property installationPath
    $devCmd = Join-Path $vsPath "Common7\Tools\VsDevCmd.bat"
    $src = Join-Path $projectRoot "Temp\lr"

    if (-not (Test-Path (Join-Path $src ".git"))) {
        Write-Host "Klonowanie krafton-ai/llama.cpp (branch raon-1-nano)..." -ForegroundColor Cyan
        & git -c core.longpaths=true clone --branch raon-1-nano --depth 1 https://github.com/krafton-ai/llama.cpp.git $src
    }

    Write-Host "Kompilowanie llama-server.exe (Release x64)..." -ForegroundColor Cyan
    $cmd = "`"$devCmd`" -arch=x64 -host_arch=x64 && cd /d `"$src`" && cmake -B build -A x64 -DGGML_NATIVE=OFF -DLLAMA_BUILD_TESTS=OFF -DLLAMA_BUILD_EXAMPLES=OFF -DLLAMA_CURL=OFF -DLLAMA_BUILD_UI=OFF -DLLAMA_USE_PREBUILT_UI=OFF && cmake --build build --config Release --target llama-server -j 8"
    & cmd.exe /c $cmd
    if ($LASTEXITCODE -ne 0) { throw "Kompilacja llama-server nie powiodla sie." }

    Copy-Item "$src\build\bin\Release\llama-server.exe" $binDir -Force
    Copy-Item "$src\build\bin\Release\*.dll" $binDir -Force -ErrorAction SilentlyContinue
    Write-Host "Zainstalowano wbudowany runtime Raon w: $binDir" -ForegroundColor Green
} else {
    Write-Host "Wbudowany llama-server.exe juz istnieje: $serverExe" -ForegroundColor Green
}
