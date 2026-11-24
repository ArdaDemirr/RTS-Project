<#
.SYNOPSIS  One-command setup for the Emberfront AI layer (ai/). Safe to re-run.
.DESCRIPTION
  1. creates ai/.venv (Python 3.12) if missing and installs ai/pyproject.toml dependencies (+ pytest)
  2. checks Ollama and pulls llama3.1:8b if missing (use -SkipOllama to skip)
  3. creates ai/.env from ai/.env.example if missing, with a random GATEWAY_TOKEN (never overwrites, never printed)
  3b. installs PyTorch (CPU) for Laya if `import torch` fails
  4. runs the ai tests
  -DryRun only prints what would happen and changes nothing.
#>
param([switch]$DryRun, [switch]$SkipOllama, [switch]$SkipTests)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$ai = Join-Path $root 'ai'
$venv = Join-Path $ai '.venv'
$py = Join-Path $venv 'Scripts\python.exe'
$envFile = Join-Path $ai '.env'
$model = 'llama3.1:8b'

function Step($m) { Write-Host "==> $m" -ForegroundColor Cyan }
function Do-Run($desc, [scriptblock]$cmd) {
    if ($DryRun) { Write-Host "    [dry-run] $desc" } else { & $cmd }
}

# 1. venv
Step 'Python virtual environment (ai/.venv)'
if (-not (Test-Path $py)) {
    $launcher = $null
    if (Get-Command py -ErrorAction SilentlyContinue) {
        & py -3.12 -c "import sys" 2>$null
        if ($LASTEXITCODE -eq 0) { $launcher = @('py', '-3.12') }
    }
    if (-not $launcher -and (Get-Command python -ErrorAction SilentlyContinue)) {
        $v = & python -c "import sys; print('%d.%d' % sys.version_info[:2])"
        if ($v -eq '3.12') { $launcher = @('python') }
    }
    if (-not $launcher) { throw 'Python 3.12 not found. Install it from https://www.python.org/downloads/ and re-run.' }
    Do-Run "create venv with: $($launcher -join ' ') -m venv ai/.venv" {
        & $launcher[0] @($launcher[1..($launcher.Count)] | Where-Object { $_ }) -m venv $venv
        if ($LASTEXITCODE -ne 0) { throw 'venv creation failed' }
    }
} else { Write-Host '    exists' }

Step 'Install dependencies from ai/pyproject.toml'
Do-Run 'pip install runtime + dev dependencies' {
    & $py -m pip install --quiet --upgrade pip
    $deps = & $py -c "import tomllib; d=tomllib.load(open(r'$ai\pyproject.toml','rb'))['project']; print('\n'.join(d['dependencies']+d['optional-dependencies']['dev']))"
    $req = New-TemporaryFile
    try {
        Set-Content -Path $req -Value $deps -Encoding ascii
        & $py -m pip install --quiet -r $req
        if ($LASTEXITCODE -ne 0) { throw 'pip install failed' }
    } finally { Remove-Item $req -Force }
}

# 1b. PyTorch (CPU) for the Laya layer (ai/laya). Non-fatal: without it the gateway still runs, /v1/laya returns 503.
Step 'PyTorch CPU build (Laya layer)'
$hasTorch = $false
if (Test-Path $py) { & $py -c "import torch" 2>$null; $hasTorch = ($LASTEXITCODE -eq 0) }
if ($hasTorch) { Write-Host '    already installed' }
else {
    Do-Run 'pip install torch --index-url https://download.pytorch.org/whl/cpu (about 200 MB)' {
        & $py -m pip install --quiet torch --index-url https://download.pytorch.org/whl/cpu
        if ($LASTEXITCODE -ne 0) {
            Write-Warning 'torch install failed (network?). Laya is disabled until you run: ai\.venv\Scripts\python.exe -m pip install torch --index-url https://download.pytorch.org/whl/cpu'
        }
    }
}

# 2. Ollama
Step "Ollama + $model"
if ($SkipOllama) { Write-Host '    skipped' }
elseif (-not (Get-Command ollama -ErrorAction SilentlyContinue)) {
    Write-Warning 'Ollama not installed (https://ollama.com/download). Without it the gateway needs GROQ_API_KEY in ai/.env (LLM_PROVIDER=groq).'
} else {
    $have = (& ollama list 2>$null) -match [regex]::Escape($model)
    if ($have) { Write-Host '    model present' }
    else { Do-Run "ollama pull $model (about 5 GB)" { & ollama pull $model } }
}

# 3. .env
Step 'ai/.env'
if (Test-Path $envFile) { Write-Host '    exists, left untouched' }
else {
    Do-Run 'copy .env.example -> .env with a random GATEWAY_TOKEN' {
        $bytes = New-Object byte[] 32
        [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
        $token = ([BitConverter]::ToString($bytes) -replace '-', '').ToLower()
        $text = Get-Content (Join-Path $ai '.env.example') -Raw
        $text = $text -replace '(?m)^GATEWAY_TOKEN=.*$', "GATEWAY_TOKEN=$token"
        [System.IO.File]::WriteAllText($envFile, $text, (New-Object System.Text.UTF8Encoding($false)))
        Write-Host '    created (token generated, stored in ai/.env only)'
    }
}

# 4. tests
Step 'Tests'
if ($SkipTests) { Write-Host '    skipped' }
else {
    Do-Run 'pytest -q in ai/' {
        Push-Location $ai
        try { & $py -m pytest -q; if ($LASTEXITCODE -ne 0) { throw 'tests failed' } } finally { Pop-Location }
    }
}
Write-Host "`nDone. Start the gateway with: scripts\run-gateway.ps1" -ForegroundColor Green
