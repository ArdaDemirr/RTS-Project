#!/usr/bin/env bash
# One-command setup for the AI layer on macOS/Linux. Safe to re-run. Usage: scripts/setup-ai.sh
set -euo pipefail
ai="$(cd "$(dirname "$0")/.." && pwd)/ai"
if [ ! -x "$ai/.venv/bin/python" ]; then
  command -v python3.12 >/dev/null || { echo "Python 3.12 not found" >&2; exit 1; }
  python3.12 -m venv "$ai/.venv"
fi
py="$ai/.venv/bin/python"
"$py" -m pip install -q --upgrade pip
"$py" -c "import tomllib; d=tomllib.load(open('$ai/pyproject.toml','rb'))['project']; print('\n'.join(d['dependencies']+d['optional-dependencies']['dev']))" > "$ai/.req.tmp"
"$py" -m pip install -q -r "$ai/.req.tmp"; rm -f "$ai/.req.tmp"
echo "==> PyTorch (Laya layer)"
if "$py" -c "import torch" 2>/dev/null; then echo "    already installed"
else
  if [ "$(uname)" = "Darwin" ]; then idx=(); else idx=(--index-url https://download.pytorch.org/whl/cpu); fi
  "$py" -m pip install -q torch "${idx[@]}" || echo "WARNING: torch install failed; Laya disabled. Retry: $py -m pip install torch ${idx[*]:-}" >&2
fi
if command -v ollama >/dev/null; then
  ollama list | grep -q "llama3.1:8b" || ollama pull llama3.1:8b
else echo "WARNING: Ollama not installed (https://ollama.com/download); set GROQ_API_KEY in ai/.env instead" >&2; fi
if [ ! -f "$ai/.env" ]; then
  tok="$("$py" -c "import secrets; print(secrets.token_hex(32))")"
  sed "s/^GATEWAY_TOKEN=.*/GATEWAY_TOKEN=$tok/" "$ai/.env.example" > "$ai/.env"
  echo "created ai/.env"
fi
(cd "$ai" && "$py" -m pytest -q)
echo "Done. Start: cd ai && .venv/bin/python -m uvicorn gateway.app:app --host 127.0.0.1 --port 8765"
