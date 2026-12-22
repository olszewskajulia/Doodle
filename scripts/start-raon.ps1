<#
.SYNOPSIS
    Starts a local OpenAI-compatible KRAFTON Raon-1-nano server for Doodle creatures.
.DESCRIPTION
    Automatically detects llama-server (llama.cpp) or Ollama on PATH and launches
    KRAFTON/Raon-1-nano-gguf:Q4_K_M on a local HTTP endpoint compatible with Unity's RaonLlmClient.
.EXAMPLE
    .\scripts\start-raon.ps1
    .\scripts\start-raon.ps1 -Backend ollama
    .\scripts\start-raon.ps1 -Port 8080 -Quant Q4_K_M
#>
param(
    [ValidateSet("auto", "llama-cpp", "ollama")]
    [string]$Backend = "auto",
    [int]$Port = 8080,
    [string]$Quant = "Q4_K_M"
)

$ErrorActionPreference = "Stop"
$hfRepo = "KRAFTON/Raon-1-nano-gguf:$Quant"

$hasLlama = $null -ne (Get-Command llama-server -ErrorAction SilentlyContinue)
$hasOllama = $null -ne (Get-Command ollama -ErrorAction SilentlyContinue)

if ($Backend -eq "auto") {
    if ($hasLlama) { $Backend = "llama-cpp" }
    elseif ($hasOllama) { $Backend = "ollama" }
}

if ($Backend -eq "llama-cpp") {
    if (-not $hasLlama) {
        Write-Host "Nie znaleziono llama-server w PATH." -ForegroundColor Yellow
        Write-Host "Zainstaluj llama.cpp (np. winget install ggml.llamacpp) i uruchom skrypt ponownie." -ForegroundColor Cyan
        exit 1
    }

    Write-Host "Uruchamiam KRAFTON Raon-1-nano przez llama-server na http://127.0.0.1:$Port/v1/chat/completions ..." -ForegroundColor Green
    & llama-server -hf $hfRepo --host 127.0.0.1 --port $Port --ctx-size 4096
    exit $LASTEXITCODE
}

if ($Backend -eq "ollama") {
    if (-not $hasOllama) {
        Write-Host "Nie znaleziono ollama w PATH." -ForegroundColor Yellow
        Write-Host "Pobierz Ollama z https://ollama.com/download i uruchom skrypt ponownie." -ForegroundColor Cyan
        exit 1
    }

    Write-Host "Pobieram/uruchamiam KRAFTON Raon-1-nano w Ollama (endpoint: http://127.0.0.1:11434/v1/chat/completions)..." -ForegroundColor Green
    Write-Host "W grze: ESC -> kliknij preset 'Ollama (:11434)' -> 'Testuj polaczenie'." -ForegroundColor Cyan
    & ollama run "hf.co/$hfRepo"
    exit $LASTEXITCODE
}

Write-Host "Nie wykryto lokalnego runtime LLM (llama-server ani ollama)." -ForegroundColor Yellow
Write-Host ""
Write-Host "Wybierz jedna z opcji, aby uruchomic model KRAFTON Raon-1-nano lokalnie:" -ForegroundColor Cyan
Write-Host "  1) llama.cpp (zalecane dla Raon-1):"
Write-Host "     winget install ggml.llamacpp"
Write-Host "     llama-server -hf $hfRepo --host 127.0.0.1 --port $Port"
Write-Host ""
Write-Host "  2) Ollama:"
Write-Host "     Zainstaluj z https://ollama.com/download"
Write-Host "     ollama run hf.co/$hfRepo"
Write-Host ""
Write-Host "Gra Doodle dziala rowniez bez serwera (automatyczny tryb lokalny/fallback)." -ForegroundColor Green
exit 0
