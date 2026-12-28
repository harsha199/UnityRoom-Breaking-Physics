# The Wooden Room's objects

Everything in the Wooden Room that breaks. Look here first when someone asks for a new object: it may already exist.

- **Size** is in Unity's axes: x wide, y high, z deep, before turning.
- **Place** is in the room's own axes: x right, y away from the start, z up. In Unity that is (-x, z, -y).
- **Textures** counts files. On the phone each is at most 512 px. Items share files with the same content.
- **Triangles** are without the invisible collision shapes.

## From the room study: 23 kinds, 45 things

Places are in `Assets/_Project/Rooms/Wooden/layout.json`. *Rage Room > Build Wooden Room* puts them in. All of them come from Poly Haven models and wood textures (CC0).

| Id | Name | How many | Weight each (kg) | Size x · y · z (m) | Pieces | Triangles whole | Triangles in pieces | Textures | Price | Place x, y, z (m) | How it stands |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `wd_armchair` | Armchair | 1 | 31.1 | 1.14 x 1.17 x 1.13 | 23 | 4,500 | 9,588 | 3 | $380 | -3.00, 8.55, 0.00 | stands |
| `wd_basket` | Wire Basket | 1 | 1.8 | 0.51 x 0.35 x 0.46 | 13 | 3,960 | 3,960 | 2 | $35 | -1.74, 5.72, 0.00 | stands |
| `wd_bench` | Candle Table | 1 | 21.0 | 0.80 x 0.80 x 0.65 | 23 | 540 | 1,456 | 8 | $160 | -3.35, 4.22, 0.00 | stands |
| `wd_books` | Encyclopedia Set | 22 | 13.5 | 0.76 x 0.34 x 0.23 | 47 | 4,500 | 15,476 | 3 | $45 | -3.35, 9.80, 1.04 and 21 more | stands |
| `wd_camera` | Camera | 1 | 1.2 | 0.40 x 0.12 x 0.32 | 18 | 2,000 | 3,306 | 3 | $260 | 4.03, 6.15, 2.28 | stands |
| `wd_candelabra` | Candelabra | 1 | 3.8 | 0.33 x 0.68 x 0.32 | 27 | 4,874 | 13,294 | 6 | $190 | -3.35, 4.20, 0.74 | stands |
| `wd_cat` | Cat Statue | 1 | 10.5 | 0.35 x 0.59 x 0.50 | 29 | 1,500 | 4,972 | 5 | $60 | 0.12, 7.95, 0.76 | stands |
| `wd_chair` | Desk Chair | 1 | 12.0 | 0.56 x 1.13 x 0.71 | 21 | 4,500 | 8,848 | 3 | $140 | -0.82, 8.90, 0.00 | stands |
| `wd_chandelier` | Chandelier | 1 | 13.5 | 1.02 x 1.15 x 1.11 | 54 | 5,000 | 8,000 | 3 | $780 | 0.10, 7.00, 2.96 | hangs from the ceiling |
| `wd_clock` | Mantel Clock | 1 | 2.9 | 0.15 x 0.20 x 0.41 | 21 | 2,000 | 6,350 | 3 | $180 | 4.05, 4.30, 1.70 | stands |
| `wd_desk` | Writing Desk | 1 | 90.0 | 2.67 x 0.83 x 1.02 | 42 | 2,576 | 4,476 | 11 | $520 | 0.12, 8.05, 0.00 | stands |
| `wd_flying_vase` | Flower Vase | 1 | 2.7 | 0.52 x 0.60 x 0.37 | 37 | 9,500 | 12,562 | 8 | $110 | 0.75, 7.90, 0.83 | stands |
| `wd_ladder` | Library Ladder | 1 | 27.0 | 1.09 x 3.61 x 0.67 | 33 | 1,476 | 2,348 | 5 | $90 | 3.31, 3.85, -0.01 | stands |
| `wd_painting` | Oil Painting | 1 | 6.5 | 1.06 x 1.23 x 0.14 | 5 | 9,068 | 9,156 | 8 | $650 | 0.10, 9.88, 1.93 | hangs on the wall |
| `wd_plant` | Potted Plant | 1 | 13.5 | 0.92 x 1.47 x 0.83 | 31 | 9,684 | 41,206 | 8 | $45 | 3.44, 7.00, 0.00 | stands |
| `wd_radio` | Valve Radio | 1 | 7.2 | 0.33 x 0.34 x 0.42 | 27 | 2,500 | 4,226 | 3 | $95 | 3.93, 5.01, 1.20 | stands |
| `wd_sconce` | Wall Lamp | 2 | 2.2 | 0.25 x 0.34 x 0.15 | 16 | 2,000 | 4,184 | 3 | $85 | -4.05, 5.55, 3.08; -4.05, 7.75, 3.08 | hangs on the wall |
| `wd_shield` | Kite Shield | 1 | 7.3 | 0.11 x 1.14 x 0.45 | 26 | 7,016 | 8,564 | 8 | $420 | -4.13, 6.15, 1.48 | hangs on the wall |
| `wd_side_table` | Side Table | 1 | 4.5 | 0.39 x 0.77 x 0.39 | 21 | 4,500 | 8,116 | 3 | $150 | 3.35, 8.60, 0.00 | stands |
| `wd_tv` | Old Television | 1 | 21.0 | 0.50 x 0.43 x 0.62 | 41 | 3,780 | 9,194 | 5 | $240 | 3.91, 6.75, 1.20 | stands |
| `wd_tv_small` | Portable Television | 1 | 12.0 | 0.36 x 0.39 x 0.39 | 37 | 3,250 | 8,946 | 5 | $130 | 3.91, 6.05, 1.20 | stands |
| `wd_vase` | Ceramic Vase | 1 | 2.1 | 0.15 x 0.26 x 0.15 | 37 | 4,500 | 12,428 | 5 | $120 | 4.05, 7.35, 1.75 | stands |
| `wd_video_camera` | Cine Camera | 1 | 3.0 | 0.25 x 0.26 x 0.21 | 17 | 2,500 | 5,460 | 3 | $390 | 4.03, 5.55, 2.28 | stands |

## Made for the room since: 6 kinds

Places are in `Assets/_Project/Data/Rooms/WoodenRoom.objects.json`. *Rage Room > Give Wooden Room Its Objects* puts them in the finished room, without a light bake. *Build Wooden Room* reads the same file. The models are made by `Tools/ContentGen/wooden/build_objects.py`.

| Id | Name | How many | Weight each (kg) | Size x · y · z (m) | Pieces | Triangles whole | Triangles in pieces | Textures | Price | Place x, y, z (m) | How it stands |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `wd_gear_model` | Gear Model | 1 | 3.1 | 0.36 x 0.29 x 0.14 | 26 | 4,028 | 4,536 | 5 | $220 | 3.35, 8.60, 0.77 | stands |
| `wd_unicorn` | Winged Unicorn | 1 | 33.5 | 1.07 x 1.17 x 1.22 | 73 | 10,912 | 11,712 | 8 | $1,200 | 1.10, 5.40, 0.00 | walks |
| `wd_music_box` | Music Box | 1 | 4.6 | 0.33 x 0.29 x 0.24 | 48 | 4,498 | 5,796 | 11 | $210 | -3.93, 6.95, 1.01 | stands |
| `wd_grandfather_clock` | Grandfather Clock | 1 | 72.9 | 0.50 x 2.10 x 0.31 | 74 | 11,136 | 13,124 | 7 | $850 | 4.00, 1.25, 0.00 | stands |
| `wd_low_bookshelf` | Low Bookshelf | 1 | 27.8 | 1.22 x 0.71 x 0.30 | 55 | 9,734 | 17,168 | 6 | $240 | -4.10, 3.00, 0.00 | stands |
| `wd_old_books` | Old Books | 4 | 7.1 | 0.43 x 0.23 x 0.18 | 26 | 1,492 | 1,492 | 5 | $85 | the low bookshelf, two on each shelf | stands |

**Gear Model.** Turn its crank with a hit and six brass gears turn by their tooth counts: 16, 32, 14, 26, 14 and 20. Knock a gear out and every gear after it stops. Its gears roll away, its paper drawing glides down, its walnut splits.

**Winged Unicorn.** It walks up and down a lane of 2.1 m, across the open middle of the room, by itself at 0.35 m/s, steps with its legs and beats its wings, all by tooth count: 10, 20, 19, 22, then 16 for the legs, 10 for the wings and 8 for the show gears in neck and tail. It turns round at each end and when you or something heavy is in its way. Push it and it goes up to 1.2 m/s, its wings with it, then falls back to its own pace. Hit it and it loses horn, feathers, legs, boards and gears; the gears roll away. Without its main gear it glides on with legs and wings still. Without a road wheel, or the gear on its driving axle, it stops. How far it walks is `ahead` and `back` in the room's file. Print files are in `Builds/wd_unicorn/`.

**Music Box.** It stands open on the left counter. A hit turns its crank, and its pinned drum, gears and air brake follow by their tooth counts: 12, 24 and 10. Knock a gear out and every gear after it stops. Its drum, gears, knob and feet roll away, the card in its lid glides down, and its wood splits. It plays no tune. It came as finished files, so `build_objects.py` does not make it.

**Grandfather Clock.** It stands against the right wall, before the shelves. Its hands show the time on the device, its pendulum swings once a second, its gears creep round with the minute hand, and it ticks softly each time the pendulum passes the middle (`RealClock`). The Effects slider sets how loud. When a piece comes off, or it falls over, it stops where it was; Reset sets it to the right time. Three solid blows take it apart: glass, wood, brass gears and finials that roll away, and two heavy weights. It came as finished files, so `build_objects.py` does not make it.

**Low Bookshelf.** A low oak bookcase against the left wall under the first window. Its thin back slats go first, boards split along the grain, its screws pop out whole and three loose papers glide down. It came as finished files.

**Old Books.** Rows of eleven old bound books on the low bookshelf. A hit knocks loose the books near it; a sledgehammer splits covers from pages; loose pages glide down. It came as finished files.

## The logs

Places are in `Assets/_Project/Data/Rooms/WoodenRoom.logs.json`. A log is chopped, not broken into fixed pieces, so it has no piece or triangle count here.

| Id | Name | Length (m) | Thickness (m) | Place x, y (m) | How it stands |
|---|---|---|---|---|---|
| `wd_big_log` | Big Log | 1.20 | 0.34 | -1.70, 6.75 | lies |
| `wd_small_log` | Small Log | 0.45 | 0.28 | -1.10, 4.00 | upright |
| `wd_big_log` | Old Big Log | 3.60 | 1.02 | -0.68, 2.79 | lies |
| `wd_small_log` | Old Small Log | 1.80 | 1.12 | -2.60, 0.00 | upright |

## Not objects yet

These are part of the room's shell: the bookcases, the fitted cabinets, the 34 book rows above 2.3 m, the 42 papers on the floor and the 3 swords on the wall. `Docs/plans/2026-12-25-wooden-room-objects.md` says in which phase each becomes an object.

## The room's limits

| | Now | Limit |
|---|---|---|
| Breakable things, with the logs | 53 | 200 |
| Loose sheets of paper at High | 60 | 60, the oldest is reused |
| App download for all phases | see the plan | 15 MB |
