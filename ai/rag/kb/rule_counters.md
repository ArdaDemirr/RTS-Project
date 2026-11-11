---
source_id: rule_counters
type: rule
title: Unit counters (rock-paper-scissors)
---
Combat is rock-paper-scissors. Spearmen counter cavalry and knights (double damage). Archers and riflemen beat spearmen and swordsmen from range. Cavalry and knights beat archers and workers but lose to spearmen. Swordsmen deal double damage to buildings.
Damage multipliers by attacker (from combat data):
- Archer: bonus vs infantry x1.5; reduced vs building x0.4.
- Cavalry: bonus vs worker x1.2, ranged x1.5; reduced vs building x0.5.
- Knight: bonus vs worker x1.2, ranged x1.5; reduced vs building x0.6.
- Spearman: bonus vs cavalry x2.0; reduced vs building x0.6.
- Swordsman: bonus vs building x2.0; reduced vs none.
- Worker: bonus vs none; reduced vs building x0.5.
Armor classes: worker, infantry, ranged, cavalry, building.
Damage formula: max(1, round(base_damage * multiplier + tech_bonus - target_armor)).
