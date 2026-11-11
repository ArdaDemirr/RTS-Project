<# Starts the AI gateway on http://127.0.0.1:8765 (Ctrl+C to stop). Run scripts\setup-ai.ps1 first. #>
param([int]$Port = 8765)
$ai = Join-Path (Split-Path -Parent $PSScriptRoot) 'ai'
$py = Join-Path $ai '.venv\Scripts\python.exe'
if (-not (Test-Path $py)) { throw 'ai/.venv missing. Run scripts\setup-ai.ps1 first.' }
if (-not (Test-Path (Join-Path $ai '.env'))) { throw 'ai/.env missing. Run scripts\setup-ai.ps1 first.' }
Set-Location $ai
& $py -m uvicorn gateway.app:app --host 127.0.0.1 --port $Port
