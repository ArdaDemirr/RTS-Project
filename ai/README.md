# Emberfront AI layer

## Setup (one command)

Windows (PowerShell, from the repo root):

    powershell -ExecutionPolicy Bypass -File scripts\setup-ai.ps1      # add -DryRun to only preview

macOS/Linux: `scripts/setup-ai.sh`. The script is safe to re-run. It creates `ai/.venv` (Python 3.12), installs the
dependencies from `ai/pyproject.toml`, pulls `llama3.1:8b` if Ollama is installed (otherwise put `GROQ_API_KEY` in
`ai/.env`), creates `ai/.env` from `.env.example` with a random `GATEWAY_TOKEN` (an existing `.env` is never touched)
and runs the tests. Requires the repo's `Assets/` folder (GameData JSON) next to `ai/`.

Start the gateway (`http://127.0.0.1:8765`, token in `ai/.env`):

    powershell -ExecutionPolicy Bypass -File scripts\run-gateway.ps1

Tests: `cd ai; .venv\Scripts\python -m pytest -q` (or `pytest ai evaluation -q` from the repo root).
API and wire format: `contracts/README.md`.
