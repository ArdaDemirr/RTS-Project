# RAG hybrid retrieval (BM25 + nomic-embed-text, RRF)

Set: `ai/rag/tests/data/retrieval_set.json`, 36 questions (12 exact-keyword, 24 paraphrased; 10 Turkish, 26 English), each with
1-3 acceptable KB doc ids. Run: `python -m rag.eval_retrieval [--sweep]` from `ai/`. KB = 37 docs.

## Accuracy

| subset (n) | bm25 hit@1 | hybrid hit@1 | bm25 hit@3 | hybrid hit@3 |
|---|---|---|---|---|
| all (36) | 14 (39%) | 19 (53%) | 21 (58%) | 25 (69%) |
| keyword (12) | 8 | 10 | 10 | 12 |
| paraphrase (24) | 6 | 9 | 11 | 13 |

Remaining 11 hybrid misses: all 9 Turkish paraphrases (nomic-embed-text is English-centric; Turkish queries are close to
noise for both retrievers) plus 2 English ("fast mounted unit ... runs away", "block enemies ... let my own units pass").
English paraphrases only (14): hit@3 bm25 10 -> hybrid 12, hit@1 5 -> 8; Turkish paraphrases (10): 1 -> 1. The set was tuned on, so treat the gain as indicative.

## Chosen parameters (`ai/rag/search.py`)

RRF k = 10 (was 60), dense weight 2.0 (BM25 1.0), cosine floor 0.4, plus a 0.6 floor when BM25 has no hit at all
(nonsense queries like "zzqxv" score 0.43-0.55 against the KB, so a single 0.3 floor let junk through). Sweep (k 5-60,
floor 0-0.65, weight 0.5-3): hit@3 plateaus at 25/36 for many settings, so the choice is a middle of the plateau, not the
sharpest point (k=5/w=3 gets hit@1 20 but is more brittle). Default `RAG_MODE=auto` unchanged. Dense uses the nomic task
prefixes (`search_query: ` / `search_document: `), and the cache (`ai/rag/embeddings_cache.npz`, gitignored) is keyed by sha256
of model name + every doc id and body, so editing the KB re-embeds automatically.

## Latency (Windows, Unity editor open in the background, Ollama on GPU)

| item | value |
|---|---|
| cold start, model unloaded, no cache (embed 37 docs) | 3.1 s (first-ever load measured 54 s while the model was being pulled into memory) |
| start from cache file (includes one query embed) | 0.43 s |
| per query, bm25 only | 0.1 ms median, 0.3 ms p95 |
| per query, hybrid | 404 ms median, 438 ms p95 (about 0.4 s added, one /api/embed call) |
| embedder RAM | `ollama ps`: 335 MB (100% GPU); llama-server process working set ~715 MB; ollama itself 35 MB |

An embed call after the model was unloaded took ~5.5 s, over the 5 s query timeout, so queries now send `keep_alive: 30m`
to keep the model resident. If a query embed fails/times out the retriever backs off for 60 s and answers with BM25.

## Answer-time safety

The gateway warm-up (`start_rag_warm`) embeds the KB in a daemon thread, so startup and the LLM warm-up are not blocked.
A question arriving during the warm-up simply pays the lazy build once (cache hit afterwards). The added ~0.4 s per
retrieval is small against LLM answer times of seconds but is not zero.

## Risks

- Turkish questions get essentially no dense benefit; a Turkish->English keyword map or a multilingual embedder (bge-m3,
  needs a new download) would be the next step.
- 36 labels is small; parameters are tuned on the same set.
- Cosine floors depend on the embedding model; changing `RAG_EMBED_MODEL` requires re-tuning (cache re-keys itself).
