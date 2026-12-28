# Physics checks

The kit's physics numbers (materials, masses, balance, inertia and collision hulls, each as the game builds it) run through a second physics engine in the test cases of spec §6.13: drops, throws, bounces, rolls, a bat swing and the champagne towers. The kit then scores each Bullet impact through its own breaking code and judges the result against the line in the spec. You don't need any of this to play; it's for anyone changing materials, masses or models.

This file is written by `Tools/PhysicsCheck/report.py`. Don't edit it by hand: see `Tools/PhysicsCheck/README.md` to rerun the checks.

## Engine

- **Engine:** bullet (pybullet 3.2.7 (API 202010061))
- **Time step:** 1/240 s
- **Sources:** `results.json` 838d456e511ff821, `kit.json` ef6f4a633b092f30 (SHA-256, first 16 hex digits)

## Method

1. Test X01 builds every calibration item from its real meshes with the kit's own `ItemBuilder` and exports the game's numbers (`data/materials.json`, `data/items.json`).
2. `run_checks.py` runs each case in Bullet with those numbers: the item's convex hulls, mass, centre of mass and inertia, and the per-pair friction, bounce and rolling resistance. It records the peak impulse a contact carried in its first 20 ms, where, and how fast.
3. Tests X03–X13 feed each Bullet impact into the real glue graph of the real item, the way `Breakable.OnPartCollision` scores a hit:
   - damage = FractureImpulse(max(peak impulse, μ·v), μ, v) × HardnessFactor(striker, target);
   - FractureImpulse(J, μ, v) = J · max(v, 1)^0.2 · max(μ, 0.01)^−0.4 (μ: the reduced mass; a short, hard blow breaks more than a slow push with the same impulse);
   - HardnessFactor = clamp01(striker hardness ÷ target hardness)².
4. The kit column is that damage and what the glue graph did with it. The verdict is the spec's line.

## Cases

| Test | Case | What must happen | Bullet | Kit | Verdict |
|---|---|---|---|---|---|
| X03 | `drop_bottle_0.3m` | dropped 30 cm onto concrete, it stays in one piece | peak 1.30 N·s at 1.47 m/s | 1.83 N·s → holds, 0/292 bonds, 1 part | PASS |
| X03 | `drop_bottle_1m` | dropped 1 m onto concrete, it breaks | peak 2.26 N·s at 2.48 m/s | 3.53 N·s → Shatter, 170/292 bonds, 19 parts | PASS |
| X04 | `tumbler_off_table` | a tumbler off a 75 cm table onto concrete breaks | peak 1.19 N·s at 3.87 m/s | 2.78 N·s → Shatter, 142/142 bonds, 52 parts | PASS |
| X05 | `plate_flat_1m_tile` | a dinner plate dropped flat from 1 m onto tile breaks | peak 2.84 N·s at 4.41 m/s | 4.83 N·s → Shatter, 59/110 bonds, 11 parts | PASS |
| X06 | kit only | wine_bottle_a: a knuckle tap anywhere leaves every bond at full health | — | 0.38 N·s at each of 69 pieces → no bond weakened | PASS |
| X06 | kit only | tumbler: a knuckle tap anywhere leaves every bond at full health | — | 0.38 N·s at each of 52 pieces → no bond weakened | PASS |
| X06 | kit only | dinner_plate: a knuckle tap anywhere leaves every bond at full health | — | 0.38 N·s at each of 45 pieces → no bond weakened | PASS |
| X06 | kit only | wine_glass: a knuckle tap anywhere leaves every bond at full health | — | 0.38 N·s at each of 46 pieces → no bond weakened | PASS |
| X06 | kit only | coupe: a knuckle tap anywhere leaves every bond at full health | — | 0.38 N·s at each of 43 pieces → no bond weakened | PASS |
| X06 | kit only | window_pane: a knuckle tap anywhere leaves every bond at full health | — | 0.38 N·s at each of 66 pieces → no bond weakened | PASS |
| X06 | kit only | ceramic_vase_01: a knuckle tap anywhere leaves every bond at full health | — | 0.38 N·s at each of 42 pieces → no bond weakened | PASS |
| X06 | kit only | antique_ceramic_vase_01: a knuckle tap anywhere leaves every bond at full health | — | 0.38 N·s at each of 39 pieces → no bond weakened | PASS |
| X07 | `swing_vase_terracotta` | one full bat swing shatters the ceramic_vase_01 | peak 11.74 N·s at 16.95 m/s | 25.61 N·s → Shatter, 81/118 bonds, 21 parts | PASS |
| X07 | `swing_vase_porcelain` | one full bat swing shatters the antique_ceramic_vase_01 | peak 14.06 N·s at 16.95 m/s | 22.62 N·s → Shatter, 87/112 bonds, 21 parts | PASS |
| X08 | `stone_pane_15` | a 0.4 kg stone at 15 m/s breaks the pane | peak 6.39 N·s at 15.00 m/s | 17.42 N·s → Shatter, 160/164 bonds, 62 parts | PASS |
| X08 | `stone_pane_5` | at 5 m/s it cracks the pane at most | peak 2.19 N·s at 5.00 m/s | 4.81 N·s → holds, 0/164 bonds, 1 part | PASS |
| X09 | `football_pane_15` | a football at 15 m/s doesn't break the pane | peak 8.20 N·s at 15.00 m/s | 0.61 N·s → holds, 0/164 bonds, 1 part | PASS |
| X09 | `football_wine_glass_15` | it knocks a wine glass over | peak 2.90 N·s at 15.00 m/s | knocked over (Bullet) | PASS |
| X10 | `watermelon_1m` | a watermelon dropped 1 m onto concrete cracks | peak 28.86 N·s at 4.41 m/s | 19.07 N·s → Crack, 12/62 bonds, 1 part | PASS |
| X10 | `watermelon_2m` | dropped 2 m, it splits open | peak 41.07 N·s at 6.25 m/s | 29.09 N·s → Split, 36/62 bonds, 3 parts | PASS |
| X11 | `swing_vase_terracotta` | one full bat swing cracks a watermelon open (the vase swing's bat) | peak 11.74 N·s at 16.95 m/s | 25.21 N·s → Split, 26/62 bonds, 2 parts | PASS |
| X11 | kit only | a katana edge (0.5 kg at 25 m/s) cuts a watermelon in half | — | cut, 110 J left | PASS |
| X12 | `roll_bottle_concrete` | a wine bottle rolled at 2 m/s across concrete | rolled 0.60 m | stops after 0.60 m (Bullet) | measured |
| X12 | `roll_bowling_oak_7` | a bowling ball keeps ≥ 96% of its speed over 10 m of oak | kept 98.6% over 10.0 m | keeps 98.6% (Bullet) | PASS |
| X12 | `bounce_football_1m` | a football dropped 1 m comes back 0.56–0.72 m (e 0.75–0.85) | rebound 0.67 m | comes back 0.67 m (Bullet) | PASS |
| X12 | `bounce_baseball_1m` | a baseball dropped 1 m comes back 0.25–0.30 m (e 0.5–0.55) | rebound 0.29 m | comes back 0.29 m (Bullet) | PASS |
| X13 | `tower_3` | 3 tiers: stand 60 s with nothing moving 1 cm, and one bat hit brings ≥ 90% down | moved 0.2 mm; 100% down | moved 0.2 mm; 100% down (Bullet) | PASS |
| X13 | `tower_4` | 4 tiers: stand 60 s with nothing moving 1 cm, and one bat hit brings ≥ 90% down | moved 0.4 mm; 90% down | moved 0.4 mm; 90% down (Bullet) | PASS |
| X13 | `tower_5` | 5 tiers: stand 60 s with nothing moving 1 cm, and one bat hit brings ≥ 90% down | moved 0.4 mm; 100% down | moved 0.4 mm; 100% down (Bullet) | PASS |
| X24 | `punching_bag_swing` | the full bat swing sends the bag out as far as Bullet's within 10% | peak 13.92 N·s at 0.03 m/s | kit 7.8°, Bullet 7.7° | PASS |
| X24 | `punching_bag_swing` | and out and back past rest in Bullet's time within 5% | peak 13.92 N·s at 0.03 m/s | kit 2.34 s, Bullet 2.32 s | PASS |
| X25 | `candy_spill` | the spill lies at least as wide as the kit's sliding sweets and no wider than a whole fall skidded away (90th percentile) | — | kit 0.98 m to 6.06 m, Bullet 2.52 m, 45% left on the table | PASS |
| X25 | `candy_spill` | and is all still within 1 s of Bullet's | — | kit 1.4 s, Bullet 2.1 s | PASS |

Rows marked *measured* have no line in §6.13 to judge them by. They're recorded for later work:
- `roll_bottle_concrete`: a wine bottle rolled at 2 m/s across concrete, stops after 0.60 m (Bullet).

**32 passed, 0 failed, 1 measured, 0 not checked.**

## The champagne towers

Each tower is k × k coupes on tier k, rim to rim. It settles for 2 s, then must stand 60 s with no coupe moving more than 1 cm. Then a bat barrel at 17 m/s is driven into the bottom-corner coupe. A coupe has fallen if it dropped 2 cm or tipped 30°. The settled poses are saved to `Assets/_Project/Data/Rooms/ChampagneTower_{k}.json`.

| Tower | Coupes | Most any coupe moved in 60 s | Fallen after one bat hit |
|---|---|---|---|
| `tower_3` | 14 | 0.2 mm | 14 of 14 (100%) |
| `tower_4` | 30 | 0.4 mm | 27 of 30 (90%) |
| `tower_5` | 55 | 0.4 mm | 55 of 55 (100%) |

## Tuned constants

The glue of each material preset (glue version 4), as Setup gives it. Bond strength is N·s per m² of shared face; λ is how far a blow's load spreads (m); the joint factor is the share of the strength that bonds between an item's parts (a chair's joints) get. The comments beside each preset in `DefaultContent.cs` give the window its tests allow.

| Preset | Bond strength | λ (m) | Crack share | No-effect share | Joint factor | Threshold (N·s) | Hardness | Cut resistance (J/m²) |
|---|---|---|---|---|---|---|---|---|
| Glass | 7800 | 0.3 | 0.8 | 0.8 | 0.6 | 1.5 | 0.9 | can't be cut |
| Tempered_Glass | 7800 | 0.3 | 0.8 | 0.8 | 0.6 | 1.5 | 0.9 | can't be cut |
| Ceramic | 3400 | 0.15 | 0.5 | 0.7 | 0.6 | 2.5 | 0.85 | can't be cut |
| Porcelain_Heavy | 6000 | 0.3 | 0.6 | 0.3 | 0.6 | 36 | 0.95 | can't be cut |
| Wood_Light | 75000 | 0.03 | 0.2 | 0.3 | 0.3 | 8 | 0.6 | 60000 |
| Wood_Heavy | 85000 | 0.03 | 0.2 | 0.3 | 0.3 | 14 | 0.65 | 100000 |
| Electronics | 4500 | 0.1 | 0.3 | 0.3 | 0.6 | 6 | 0.7 | can't be cut |
| Terracotta | 3600 | 0.05 | 0.35 | 0.6 | 0.6 | 2 | 0.6 | can't be cut |
| Laminated_Glass | 7800 | 0.3 | 0.8 | 0.8 | 0.6 | 4 | 0.9 | can't be cut |
| Metal | 80000 | 0.03 | 0.1 | 0.3 | 0.6 | 6 | 0.95 | can't be cut |
| Sheet_Metal | 80000 | 0.45 | 0.1 | 0.1 | 0.6 | 6 | 0.95 | can't be cut |
| Stone | 3700 | 0.3 | 0.3 | 0.5 | 0.6 | 20 | 0.95 | can't be cut |
| Food | 1070 | 0.18 | 0 | 0.2 | 0.6 | 3 | 0.2 | 1500 |
| Plastic | 50000 | 0.08 | 0.2 | 0.3 | 0.6 | 5 | 0.5 | 10000 |
| Cardboard | 150000 | 0.04 | 0.1 | 0.2 | 0.6 | 3 | 0.2 | 2000 |
| PapierMache | 21000 | 0.6 | 0 | 0.05 | 0.6 | 3 | 0.2 | 1500 |
| Polycarbonate | 500 | 0.05 | 0.2 | 0.4 | 0.6 | 5 | 0.6 | can't be cut |
