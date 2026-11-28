---
source_id: rule_fog_of_war
type: rule
title: Fog of war and vision
---
The map is hidden by fog of war (vision, line of sight, scouting). Each cell is in one of three states: unexplored (black), explored but not visible (grey veil, remembered terrain only; enemy units there are not shown) and visible (clear). You only see enemies inside the vision range of your own units and buildings. Fog is recalculated every 0.25 s on a grid of 2.0 unit cells.
Unit vision: Worker 16, Spearman 18, Swordsman 20, Archer 22, Knight 24, Rifleman 25, Cavalry 26, Horse Archer 26, Dragoon 28. The units with the longest sight are Dragoon (28) and Horse Archer (26); Workers see 16.
Building vision: Castle 48, Town Center 40, Wonder 40, Watch Tower 34, Archery Range 28, Barracks 28, Church 28, Market 28, Stable 28, Blacksmith 16, House 16, Lumber Camp 16, Mining Camp 16, Windmill 16, Farm 8, Gate 8, Wall 6. The Town Center sees 40 (each age up adds vision: Age II +2, Age III +2, Age IV +2), so it spots attackers far before they arrive. Technologies that add vision to all buildings: Town Watch +4, Town Patrol +4.
Scouting with fast mounted units (Cavalry, Horse Archer, Horse Rifleman) reveals enemy positions. The AI Commander only knows what you currently see: enemies outside your vision are never listed.
