# Laya: fast decision layer in front of the LLM (evaluation, 2026-11-24)

## Method
Laya sits between a rule-based legal-action mask and the LLM. A game snapshot becomes 34 semantic features (phase,
army strengths, resources, population, events, buildings). A small MLP encoder turns them into a 32-d embedding
(34-128-128-32, 25,120 parameters, 103 KB). The encoder is trained without labels in LeJEPA style: two augmented
views per state, a predictor between their embeddings, and SIGReg against collapse. It took 26-32 s on a CPU.
Decisions come from a move book of taught examples, not from the weights. The 7 nearest examples by cosine similarity
vote on three factorized heads: production (6 options), workers (6) and army (5). Options that are illegal in the
current state are masked before the vote. Laya answers directly when confidence (the winning vote share of the
weakest head) is at least 0.6 and novelty (1 minus the best similarity) is below 0.25. Otherwise the LLM gets the
state, the legal actions and Laya's nearest examples (retrieval by Laya, reasoning by the LLM).

Teacher -> student: llama3.1:8b (Ollama, temperature 0, JSON) labelled 1000 generated states covering all five
phases. Every answer had to pass validity checks (known option, legal now, phase soft mask, no military production
when the enemy army strength is 0). Result: 1000 accepted, 0 rejected. A 1000-example rule book bootstrapped the
system before any LLM teaching.

Protocol: 5-fold cross-validation over the 1000 LLM examples. Each held-out fold is predicted by kNN over a book
built without it. Accuracy is agreement with the LLM teacher.

## Results
| Book (vote weights) | prod. | workers | army | all 3 | gated share | acc. gated | acc. not gated | novelty med / p90 | decide ms med / p95 |
|---|---|---|---|---|---|---|---|---|---|
| a rule-only (1000) | 0.32 | 0.20 | 0.64 | 0.06 | 0.53 | 0.06 | 0.06 | 0.062 / 0.165 | 0.41 / 0.64 |
| **b llm-only (800)** | **0.86** | **0.68** | **0.87** | **0.53** | 0.72 | **0.61** | 0.33 | 0.070 / 0.176 | 0.39 / 0.48 |
| c rule + llm (rule w=1) | 0.73 | 0.57 | 0.80 | 0.38 | 0.42 | 0.50 | 0.29 | 0.049 / 0.131 | 0.40 / 0.52 |
| d rule + llm (rule w=0.2) | 0.81 | 0.66 | 0.85 | 0.48 | 0.67 | 0.57 | 0.31 | 0.049 / 0.131 | 0.41 / 0.51 |

- In configuration b, the confidence gate works: gated states are 0.61 correct on all three heads and not-gated
  states 0.33. Per head on gated states: production 0.90, workers 0.73, army 0.89.
- Professor's scenario: there were 189 ENEMY_ARMY_DESTROYED states. Neither the teacher nor Laya (any
  configuration) chose military production in them. The legal mask also overrides a memory deliberately filled with
  "train soldiers" examples (unit test).
- An out-of-distribution state (400 knights, 60k of each resource) gives novelty 1.0 and is never answered by Laya
  directly.
- Sensitivity: k=11 or k=15 changed all-heads accuracy by under 1 point (0.538 and 0.540 vs 0.533). Rule weight 0.02
  reached 0.54 at k=11, no better than llm-only.

Teacher pilot (30 identical states, temperature 0):

| Model | valid | median s | agrees with rule teacher (prod. / workers / army) |
|---|---|---|---|
| llama3.1:8b | 30/30 | 2.53 | 0.30 / 0.20 / 0.83 |
| qwen2.5:7b | 29/30 | 1.85 | 0.62 / 0.07 / 0.83 |

The two models agree with each other on 29 states where both answered: production 0.17, workers 0.48, army 0.79.

Latency: Laya decides in a median of 0.4 ms. The local LLM takes 2.5 s and Groq ~4 s, so Laya is ~6,000x and ~10,000x
faster. The 100 ms budget is met with a large margin (max 0.94 ms).

## Choice
The default is configuration b. Only LLM and human (T-key) examples vote. The rule examples stay in the file and are
used only when the book has no LLM or human examples (`LAYA_SOURCES`). Mixing the rule examples in lowered every
metric, because the rule teacher and the LLM disagree on production and workers. Retraining the encoder with three
other augmentation settings did not help (all-heads accuracy 0.50-0.53), so the original `laya.pt` is kept.

## Limitations
- Accuracy is measured against the teacher's labels, which are not ground truth. The two teachers barely agree on
  production (0.17), so "correct" here means "imitates llama3.1:8b". Win-rate tests in real matches are still needed.
- The states come from a generator, not from recorded games. Novelty is low for generated states (98% below 0.25)
  but is untested on real match distributions.
- A kNN over raw normalized features scored higher than the learned encoder on this data (0.61 vs 0.53 all-heads
  accuracy). The self-supervised encoder does not yet beat the identity baseline. Its value is the learned
  similarity for novelty, plus room for richer states.
- 276 of the 1000 LLM examples were overwritten by a concurrent gateway teach and were restored from the teaching
  log. Their labels are identical, but their free-text reasons were lost. The teach path now appends to the file on
  disk instead of rewriting it from memory.

## K2 sonrası (2026-11-26)
Changes in `ai/laya/heads.py`: the train count is now `min(5, pop room, affordable)`, where affordable is
resources / unit cost from the game data JSON (`RTS_GAMEDATA_DIR`). TRAIN_*, BUILD_HOUSE and BUILD_TOWER are masked
when not even one can be paid; the farm fallback needs the wood for a farm. 32 human examples were added with
`python -m laya.teach_weak_states` (poor economy with 0 gold x16, army advantage x8, cavalry attack with 5 enemy
cavalry visible x8). The encoder was not retrained.

Fixtures after teaching: poor_economy -> NONE / GATHER_FOOD / HOLD (confident, 0.86); cavalry_north -> TRAIN_SOLDIER
(spearman) / GATHER_WOOD / DEFEND_BASE (confident, 1.0; before: train worker + assist build); army advantage ->
TRAIN_VILLAGER / GATHER_GOLD / ATTACK (confident, 0.94).

`laya_eval.py`, config b (llm-only), before -> after: production 0.862 -> 0.775, workers 0.684 -> 0.684, army 0.868 ->
0.868, all 3 heads 0.533 -> 0.480, gated share 0.724 -> 0.678, accuracy on gated 0.609 -> 0.586. The drop is a
measurement effect: 108 of the 1000 teacher production labels (llama3.1:8b, labelled without any cost check) are now
illegal because the state cannot pay for them, so Laya correctly never picks them. Workers and army are unchanged.
The professor's scenario still holds (0 military production in ENEMY_ARMY_DESTROYED) and the OOD state is still
never confident (novelty 1.0).

K2 round 2: the 32 weak-state examples now carry `"weight": 0.1` (an optional per-example vote multiplier in
`runtime.py`), so seven of them at similarity 1 weigh 3.5, below one fresh human teach (5.0). A T-key teach in these
states therefore changes the answer. laya_eval config b is unchanged from the numbers above (all-heads 0.480).
