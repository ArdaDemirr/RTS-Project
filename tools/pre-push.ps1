# Pre-push validation script for Emberfront RTS
$ErrorActionPreference = "Stop"

Write-Host "=== Running Pre-Push Validation Checks ===" -ForegroundColor Cyan

# 1. Validate GameData
Write-Host "`n[1/3] Validating GameData JSON files..." -ForegroundColor Yellow
python tools/validate_gamedata.py
if ($LASTEXITCODE -ne 0) {
    Write-Host "GameData validation failed!" -ForegroundColor Red
    exit 1
}

# 2. Scan for Secrets
Write-Host "`n[2/3] Scanning for credentials and secrets..." -ForegroundColor Yellow
python tools/scan_secrets.py
if ($LASTEXITCODE -ne 0) {
    Write-Host "Secret scanner failed!" -ForegroundColor Red
    exit 1
}

# 3. Pytest (if tests exist)
Write-Host "`n[3/3] Checking Python tests (if any)..." -ForegroundColor Yellow
if (Test-Path "ai\tests") {
    pytest ai/
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Pytest failed!" -ForegroundColor Red
        exit 1
    }
} else {
    Write-Host "No pytest directory yet, skipping." -ForegroundColor Gray
}

Write-Host "`n=== ALL PRE-PUSH CHECKS PASSED SUCCESSFULLY! ===" -ForegroundColor Green
exit 0
