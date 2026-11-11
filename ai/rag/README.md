# ai/rag - game knowledge base (RAG)

- `kb/` - generated markdown docs, one per record (`unit_*`, `building_*`, `tech_*`) plus `rule_*`. Front matter holds the stable `source_id`.
- Rebuild from GameData (run from `ai/`): `.venv/Scripts/python -m rag.build_kb` (deterministic; honours `RTS_GAMEDATA_DIR`). Commit the result.
- `search.search(query, top_k=3)` returns `[{"source_id", "score" (0..1), "text"}]`. BM25 (rank_bm25) with lowercase tokens and small synonyms (horse -> cavalry, pikeman -> spearman). The index is built lazily and cached.
- The MCP tool `search_game_knowledge(query, top_k)` calls `search()` and returns the hits; the agent cites the `source_id`s as evidence in the Envelope.
- Docs hold static rules only, never live match data.
- Tests: `.venv/Scripts/python -m pytest rag -q`.
