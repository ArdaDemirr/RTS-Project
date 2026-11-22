# RAG: Turkish query expansion (hit@3, rag/tests/data/retrieval_set.json, 36 questions)

`rag/turkish.py` maps Turkish words (folded, prefix-matched stems) to game terms and appends them to the query before
BM25 and the embedding. The 10 Turkish questions are all paraphrases; the map was written while reading them, so the
numbers are optimistic. 9 extra Turkish questions written afterwards (okçu, kışla, taş, altın, süvari, şövalye, ahır,
kule, sur kapısı) all had a right document in the top 3.

| group (n) | bm25 before | bm25 after | hybrid before | hybrid after |
|---|---|---|---|---|
| all (36) | 21 | 30 | 25 | 34 |
| keyword (12) | 10 | 10 | 12 | 12 |
| paraphrase (24) | 11 | 20 | 13 | 22 |
| Turkish (10) | 1 | 10 | 1 | 10 |
| English (26) | 20 | 20 | 24 | 24 |

hit@1 hybrid: Turkish 1 -> 8 of 10, all 19 -> 25 of 36, English 18 -> 17 (the town_center KB doc now says "350 wood"; hit@3 unchanged).
Remaining hybrid misses (English): "fast mounted unit that shoots from a distance and runs away", "block enemies but let my own
units pass". Run: `python -m rag.eval_retrieval` from ai/ (Ollama with nomic-embed-text for the hybrid line).
