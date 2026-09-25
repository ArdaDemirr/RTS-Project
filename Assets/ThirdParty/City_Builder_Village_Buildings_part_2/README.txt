City Builder: Village Buildings
Generated with polyy.ai

25 medieval village buildings as isometric PNG sprite sheets: a thatched
cottage, timber-frame house, blacksmith's forge, tavern, watermill, windmill,
stone chapel, well, bakery, stable, granary, gatehouse, watchtower,
apothecary, fisherman's hut, round cottage, wizard's tower, witch's hut,
dovecote, lumber shed, village hall, longhouse, wayside shrine, farmhouse
barn and market stall.

32 rotations per building, 9 isometric grid sizes, 3 lightings, 6 colorings,
plus normal and height maps: 180 sheets per building, 4,500 in all.

This pack comes as City_Builder_Village_Buildings_part_1.zip and City_Builder_Village_Buildings_part_2.zip; every part has the same
folder layout, so unzip them into one folder.

Contents
  sprite/{size}{lighting}/1x1_{name}_{coloring}.png
  normals/{size}/1x1_{name}.png
  heightmap/{size}/1x1_{name}.png
  LICENSE.txt

Sheets
  Each sheet is an 8 by 4 grid of cells holding 32 rotation frames in reading
  order, 11.25 degrees apart around the vertical axis. The camera sits at 30
  degrees of elevation on a 2:1 isometric grid; every building has a 1x1 tile
  footprint (the 1x1_ prefix), so its base fills one grid diamond of the size
  in the folder name (8, 12, 16, 24, 32, 48, 64, 96 or 128 px wide). Cells are
  sized to the building and differ per building and per size, for example
  thatched_cottage: 128 px grid: 134x136 px cells, 96 px grid: 100x102 px cells, 64 px grid: 67x68 px cells, 48 px grid: 50x51 px cells, 32 px grid: 33x33 px cells, 24 px grid: 24x26 px cells, 16 px grid: 17x17 px cells, 12 px grid: 13x13 px cells, 8 px grid: 9x8 px cells.
  Backgrounds are transparent.
  Lightings: sun (directional, casts shadows), studio (even), flat (albedo
  only, no shading).
  Colorings: nopalette (full color), 16bit (16 colors), 16bit_dither (16
  colors, dithered), 24bit (24 colors), voyager (custom 16 color palette),
  voyager_dither (the same, dithered).
  A building's albedo, normal and height sheets line up cell for cell at the
  same size, so one frame index reads all three maps.

Maps
  Normals: tangent-space, OpenGL convention (green = up). Dot the decoded
  vector with a light direction for relighting.
  Heightmaps: 8-bit gray, black = far, white = near. Parallax, fog by depth,
  reveals and dissolves.

Engine notes
  Godot 4:   Sprite2D with hframes 8 and vframes 4, or an AnimatedSprite2D
             from the sheet; set the frame to the rotation you want. Anchor
             the sprite at the bottom center of its cell to sit it on a tile.
  Unity:     Sprite Mode Multiple, grid slice by the cell size (sheet width
             divided by 8, height divided by 4).
  GameMaker: import the sheet as a strip or slice it into 32 subimages.
  Tiled / tile-based engines: pick the folder whose size matches your grid
  (a 64 px wide iso tile uses the 64 folders).

Buildings
  1x1_thatched_cottage
  1x1_timber_frame_house
  1x1_blacksmith_forge
  1x1_tavern_inn
  1x1_watermill
  1x1_windmill
  1x1_stone_chapel
  1x1_stone_well
  1x1_bakery
  1x1_stable
  1x1_granary_staddle
  1x1_gatehouse
  1x1_watchtower
  1x1_apothecary
  1x1_fisherman_hut
  1x1_round_cottage
  1x1_wizard_tower
  1x1_witch_hut
  1x1_dovecote
  1x1_lumber_shed
  1x1_village_hall
  1x1_longhouse
  1x1_wayside_shrine
  1x1_farmhouse_barn
  1x1_market_stall
