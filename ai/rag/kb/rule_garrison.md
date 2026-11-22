---
source_id: rule_garrison
type: rule
title: Garrison / shelter (Garnizon, Sığınma, Tahliye)
---
Units can shelter inside defensive buildings (garrison, Turkish: garnizon, sığınmak, binaya girmek). Only the Town Center (15 units), the Watch Tower (5 units) and the Castle (20 units) accept a garrison, and only once they are fully built. Any own unit except wildlife can enter (workers, soldiers); a full building takes no more.
Sheltered units are hidden from the map and cannot be hurt, and they add arrow fire to the building, so garrisoning workers or archers is the standard answer to a raid on your base. Units walk to the building before they go inside.
Ungarrison (tahliye, binadan çıkar) ejects everyone next to the building. With Back to Work (işe dön) the workers return to what they were doing before (gathering, building or repairing); without it they just stand outside.
AI Commander actions: GARRISON (building_type town_center, watch_tower or castle; optional unit_type, default workers; optional count) and UNGARRISON (building_type; optional back_to_work true). Examples: 'put the villagers into the Town Center' (köylüleri binaya sok) is GARRISON worker into town_center; 'let them out and back to work' (tahliye et, işe dön) is UNGARRISON town_center with back_to_work true.
