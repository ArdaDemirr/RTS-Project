"""Laya: fast (~ms) decision layer in front of the LLM (encoder + taught move memory + kNN vote over 3 heads).

Layers: legal action mask (rules, instant) -> Laya (3 heads) -> LLM (offline teacher + online fallback, async).
See README.md. Import laya.runtime for decide()/teach(); torch is only needed there.
"""
