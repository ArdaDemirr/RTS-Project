# Balance report (TASKS 7.3)

Run `python tools/balance/analyze.py`. Map counts come from the scene's RTSMapGenerator (per player: 32 trees, 3 gold rocks, 3 stone rocks, 6 animals).

## Findings
- Typical income per worker: farm 0.70/s, wood 0.56, stone 0.54, gold 0.47, hunt 0.50 (carry 15, ~27 unit walks).
- Gold was the slowest resource yet the most needed; stone (0.54/s) out-earned gold, and local stone (1800) was 7x the ~250 real demand (tower 125, castle 650 are the only sinks).
- Horse Archer cost 328 worker-seconds for worse stats than Dragoon (276): dominated.
- Houses were 90 worker-seconds for 5 pop; 8 houses reach the cap for only 400 wood.
- Sim: 40 workers by ~7 min, Age II at ~6.6 min with no military spend (fast but acceptable; Age II cost left alone because ai pytest `test_estimate_shortage` hard-codes 300f/150g).
- Counters (spearman > cavalry, archer > infantry, cavalry > archer) unchanged. Note: rifleman, horse_archer, dragoon have no rows in combat.json multipliers.

## Changes
| File | Field | Before | After | Reason |
|---|---|---|---|---|
| units.json | horse_archer cost | F80 W60 G50 | F60 W50 G40 | was strictly worse than Dragoon per cost |
| buildings.json | house cost | W50 | W60 | pop was too cheap (10 -> 12 wood/pop) |
| resources.json | gold_mine gather_rate | 0.7 | 0.8 | gold is the bottleneck resource |
| resources.json | stone_mine gather_rate | 0.9 | 0.75 | stone should not out-earn gold |
| resources.json | stone_mine amount | 600 | 500 | local stone 1800 -> 1500, still 6x demand but scarcer for castle/wonder |
