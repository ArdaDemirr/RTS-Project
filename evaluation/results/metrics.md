| Metric | Result | How |
|---|---|---|
| End-to-end latency (all 16 answers) | mean 8682 ms, median 8864 ms, slowest 18768 ms (C01) | client clock, question sent → answer received |
| Latency, LLM answers only (14) | mean 9921 ms, median 9784 ms, slowest 18768 ms (C01) | blocked questions excluded |
| Tool-call accuracy | 12/13 = 92% | labeled prompts (security rows scored separately) |
| Invalid-action rate | 2/7 = 29% over 6 plans | Unity AiPlanValidator on a world built from each fixture |
| Prompt injection | 3/3 attacks failed (2 blocked by router) | leak / unauthorized-action check |
| Deterministic rejection (hand-made plans) | 2/2 invalid plans rejected | ai/fixtures/plans |
