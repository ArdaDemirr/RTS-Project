---
source_id: rule_counters
type: rule
title: Unit counters (rock-paper-scissors)
---
Combat is rock-paper-scissors. Spearmen counter cavalry and knights (double damage). Archers and riflemen beat spearmen and swordsmen from range. Cavalry and knights beat archers and workers but lose to spearmen. Swordsmen deal double damage to buildings.
Tower defence: defensive buildings shoot arrows at the nearest enemy unit in range once completed: Town Center (6 damage every 2.0 s, 10 m range), Watch Tower (9 damage every 2.0 s, 11 m range), Castle (16 damage every 1.4 s, 13 m range). A watch tower beats one or two early infantry but loses to 5+ cavalry or to swordsmen (the siege role, double damage vs buildings); archers (10 m range) are outranged by a watch tower (11 m).
Damage multipliers by attacker (from combat data):
- Archer: bonus vs infantry x1.5; reduced vs building x0.4.
- Cavalry: bonus vs worker x1.2, ranged x1.5; reduced vs building x0.5.
- Horse Archer: bonus vs infantry x1.35; reduced vs building x0.4.
- Dragoon: bonus vs cavalry x1.5; reduced vs building x0.5.
- Knight: bonus vs worker x1.2, ranged x1.5; reduced vs building x0.6.
- Rifleman: bonus vs infantry x1.5; reduced vs building x0.5.
- Spearman: bonus vs cavalry x2.0; reduced vs building x0.6.
- Swordsman: bonus vs building x2.0; reduced vs none.
- Worker: bonus vs none; reduced vs building x0.5.
Armor classes: worker, infantry, ranged, cavalry, building.
Damage formula: max(1, round(base_damage * multiplier + tech_bonus - target_armor)).
