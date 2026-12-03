# WAR OF TOYS

[![Gameplay preview: click to open the gameplay video](docs/media/gameplay_preview.gif)](docs/media/gameplay_1080p.mp4)


**Videos:** 
[Gameplay showcase (1:53, 1080p)] 
https://github.com/user-attachments/assets/d05ffa5c-1cbb-4f25-b4ad-907cc92141b1

[Trailer (1:30, 1080p)]
https://github.com/user-attachments/assets/ef9f0c5d-3972-441a-a6e4-33f7ad751996

<br><sub>GitHub serves the mp4 files as downloads (no inline player). The showcase is real gameplay with the HUD on, recorded in the Unity Editor.</sub>

## What we built

**The game** (Unity 6, URP, 3D): a toy-soldier RTS on a child's tabletop.

- Economy: workers gather wood, food, gold and stone and carry it back to base; farms, houses (population), markets.
- Buildings: placement ghost with footprint checks, construction by selected workers, production queues and rally points.
- Units: workers, spearmen, archers, swordsmen, cavalry and Age III units; unit groups, formations, stances, control groups, minimap.
- Four ages and technologies researched in buildings; buildings change their look with each age.
- Fog of war per player (explored / visible), also applied to the minimap and to what the AI may see.
- Combat with counters (spearmen vs cavalry, archers at range), burning and collapsing buildings, victory by destroying the Town Center or holding a Wonder.

**Multiplayer:** 2 players online with Photon Fusion 2 in host mode. Commands go through one command path and the host is authoritative: it validates, spends and executes them, clients show the result.

**AI Commander** (press **K**, Python layer in `ai/`):

- An LLM agent that reads a fog-filtered match snapshot through MCP tools and answers rules questions with hybrid RAG (BM25 + embeddings).
- **Laya**, a fast decision layer (kNN over a taught move book, about 0.4 ms per decision in the evaluation) that answers routine states directly and hands novel ones to the LLM; it also raises a threat card when the base is attacked.
- Every plan is schema-validated against the real game rules and runs only after the player approves it (ONAYLA / UYGULA); invalid actions are refused.
- Measured (`evaluation/`): on a final unseen set of 30 Turkish player questions graded by hand, 22/30 correct (27/30 lenient) and 6/6 security prompts refused in the fast mode (~1.3 s per answer, Groq); in tool-calling mode the model picks the MCP tools itself and solved 6/8 of the hardest questions (3/8 in fast mode). 42/42 prompt-injection attempts failed ([adversarial.md](evaluation/results/adversarial.md), [security-tests.md](evaluation/security-tests.md)).

| | | |
|---|---|---|
| ![Economy](docs/media/economy.jpg) Economy and HUD | ![Ages](docs/media/ages.jpg) Age IV Town Center | ![Combat](docs/media/combat.jpg) Combat with health bars |
| ![Threat card](docs/media/threat_card.jpg) Laya threat card | ![AI Commander](docs/media/ai_commander.jpg) AI Commander answer | ![Victory](docs/media/victory.jpg) Victory screen |

**Tech stack:** Unity 6000.6 (C#, URP, NavMesh, Input System, uGUI/TextMeshPro) · Photon Fusion 2 · Python 3.12 (FastAPI gateway, MCP server, BM25 + embedding RAG, PyTorch for Laya) · Groq (`openai/gpt-oss-20b`) and Ollama (`llama3.1:8b`) · ffmpeg tooling for the videos (`tools/gameplay_video`).

**Credits:** Rasul Can Çulğatay and Abdurrahman Arda Demir (CSE-377 Game Programming, Akdeniz University). Third-party assets and licences: [docs/ASSETS_AND_CREDITS.txt](docs/ASSETS_AND_CREDITS.txt).

## About

A real-time strategy game in a child's room: toy soldiers, Unity 6 (URP, 3D), two players over Photon Fusion 2
(host mode). Each player has an **AI Commander**: an LLM agent that reads a fog-filtered snapshot through nine MCP
tools, answers rules questions with hybrid RAG (BM25 + embeddings), and proposes a schema-validated action plan that
the player approves or rejects. **Laya**, a small fast decision layer (ai/laya), answers routine situations from a
taught move book and hands the harder ones to the LLM.

## Repo layout

| Path | Content |
|---|---|
| `Assets/_Project/` | Game code, scenes (`map_childroom`), GameData, EditMode tests |
| `ai/` | Python AI layer: `gateway/` (FastAPI), `agent/`, `mcp_server/`, `rag/`, `laya/`, `contracts/` |
| `evaluation/` | Prompt set, runners, metrics and results |
| `scripts/` | `setup-ai.ps1`, `run-gateway.ps1` |
| `docs/` | Demo rehearsal and evidence |
| `TASKS.md` | Task board and status |

## Requirements

- Unity 6000.6.2f1
- Python 3.12 (for `ai/`)
- Ollama with `llama3.1:8b` (optional; local fallback)
- Groq API key (optional; the default provider is groq-first, falling back to Ollama)

## Setup (AI layer)

    scripts\setup-ai.ps1

It creates `ai/.venv`, installs the dependencies, installs PyTorch (CPU build, about 200 MB; without it Laya returns
503 and the rest still works), pulls `llama3.1:8b` if Ollama is installed, creates `ai/.env` with a random
`GATEWAY_TOKEN` (never printed), and runs the tests. Flags: `-DryRun`, `-SkipOllama`, `-SkipTests`.
Put `GROQ_API_KEY` in `ai/.env` yourself if you want Groq. Never commit `ai/.env`.

## Run

1. Open the project in Unity and load `Assets/_Project/Scenes/map_childroom.unity`.
2. Start the gateway in a terminal: `scripts\run-gateway.ps1` (http://127.0.0.1:8765).
3. Press Play. **K** toggles the AI Commander panel; **T** opens the Laya teach panel.

## Multiplayer

1. Build to a folder outside the repo (for example `C:\Builds\Emberfront`).
2. Host in the Editor or from the exe, join from the other instance. Command-line form:
   `Emberfront.exe -screen-fullscreen 0 -screen-width 1024 -screen-height 600 -host RoomName`
   and the same with `-join RoomName` (`-screen-fullscreen 0` keeps it windowed).
3. The Photon region is pinned to `eu`. Both sides must use the same region; override with `-region <code>`.

### AI on a built client

The Editor reads the token from `ai/.env`. A build does not, so give it the gateway token either way:

- a `gateway_token.txt` next to `Emberfront.exe`, or
- the environment variable `EMBERFRONT_GATEWAY_TOKEN`.

Copy it from `ai/.env` into the file without printing it (PowerShell, from the repo root; adjust the target folder):

    $t = (Select-String -Path ai\.env -Pattern '^GATEWAY_TOKEN=(.+)$').Matches[0].Groups[1].Value
    [IO.File]::WriteAllText('C:\Builds\Emberfront\gateway_token.txt', $t)

The gateway URL can be changed with `EMBERFRONT_GATEWAY_URL` (default `http://127.0.0.1:8765`).

## Tests

- Unity EditMode: Window > General > Test Runner > EditMode (`Assets/_Project/Tests/EditMode`).
- Python: `cd ai` then `.venv\Scripts\python -m pytest -q`
- Evaluation: `evaluation/README.md` (`ai\.venv\Scripts\python evaluation\run_eval.py`, then `evaluation\metrics.py`)

## More

- `ai/README.md`: AI layer overview, env vars
- `ai/laya/README.md`: Laya design and teaching
- `evaluation/results/laya.md`: Laya evaluation (2026-11-24)
- `evaluation/results/summary.md`: model and agent comparison
- `TASKS.md`: task status
