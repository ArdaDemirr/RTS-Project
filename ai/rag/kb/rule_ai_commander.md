---
source_id: rule_ai_commander
type: rule
title: AI Commander: Laya and the LLM advisor (AI Komutanı, Laya, yapay zeka modeli)
---
The Emberfront AI Commander (AI Komutanı) is the in-game strategy advisor of one player. It has two layers.
Laya is the fast decision layer (hızlı karar katmanı): a kNN (k nearest neighbours) memory of taught examples. It turns the visible game state into 34 numbers, a small encoder makes an embedding, and the 7 closest taught examples vote on three decisions (production, workers, army) in about 1 ms. The vote share is its confidence; when the state is new and far from every example, Laya says it is not sure (emin değil) and passes the nearest examples to the LLM. New examples can be taught during play.
The LLM advisor is a large language model (dil modeli): the local Llama 3.1 8B through Ollama, or the cloud model gpt-oss-20b on Groq when it is configured. It reads the question, calls the game tools over MCP (resources, army, visible enemies, technology, this knowledge base) and writes the answer and an action plan.
How it decides (nasıl karar verir): only from what the player can see now (fog of war) and the game rules in this knowledge base. Every action is checked against the game rules (building, age, cost, population) before it is shown, and the player approves or rejects it. It cannot add resources, remove the fog or change rules.
Architecture (mimari): Unity sends the fog-filtered snapshot of the match and the question to a local Python gateway (FastAPI, bearer token). The gateway routes the question (game rules, live match, off-topic, or a refused rule-breaking request), asks Laya, retrieves the matching rules from this knowledge base (BM25 plus embeddings), and runs the LLM agent with the MCP game tools. The plan is checked against the game rules in Python and again by Unity's validator before the player approves it.
What it can order: train units, build (not walls, gates or Town Centers), research, gather, garrison and ungarrison, move or attack with the army, raid, scout, expand. It cannot trade at the Market or change unit stances; the player does those.
