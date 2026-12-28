# Winged Unicorn, to print at home

A push-along toy: 20 cm tall, 21 cm long, 19 cm across the wings. Push it and the gears turn, the legs step and the wings beat. No motor.

**Nobody has printed or tested it in real life.** The computer turned it through one whole step and found no parts running into each other. It has small parts and a pointed horn: an adult must check it before a child gets it, and it is not for children under 3.

## Settings
- PLA, 0.4 mm nozzle, 0.2 mm layers, 3 walls, 20% infill. Gears, shafts, cranks, cams and pegs: 100% infill.
- Bed 220 x 220 mm. The files already lie the right way. No supports, but a 4 mm brim for `horn`, `wing_saddle` and the pegs.
- At most 190 g of filament. Moving parts have 0.25 mm of play on each side, glued parts 0.1 mm.
- Print `gear_8`, `gear_peg` and `shaft_short` first and try the fit: a gear must spin freely on a peg. If not, scrape the hole or set hole expansion to 0.1 mm.

## Parts
| File | Print | File | Print |
|---|---|---|---|
| body_left, body_right | 1 each | shaft_short | 4 |
| head_core, head_right, horn | 1 each | shaft_long | 1 |
| mane, tail | 1 each | wheel | 4 |
| gear_19, gear_20, gear_22 | 1 each | crank | 4 |
| gear_8 | 4 | cam | 2 |
| gear_10_square, gear_16_square | 2 each | leg_front, leg_hind | 2 each |
| gear_peg | 7 | hip_peg, hip_ring | 4 each |
| wing_left, wing_right, wing_saddle | 1 each | | |

Also: superglue, a piece of 1.75 mm filament (horn and wing hinges), and 4 small rubber bands for grip on the wheels.

## Putting it together
1. Lay `body_left` flat, posts up. Put the gears with round holes on their pegs and glue the pegs into the side: 20 above the rear wheel, then 19, then 22 in the middle, three 8s up the neck, one 8 by the tail. Glue only the peg's tip.
2. Push the shafts into the gears with square holes: a short one in one `gear_10_square` (rear wheels) and in both `gear_16_square` (legs), the long one in the other `gear_10_square` (wings). Set them in place, teeth meshing, and the last short shaft at the front wheels.
3. Glue `head_core`, `mane` and `tail` on the inside of `body_left`. Set `wing_saddle` in the notch in the back.
4. Put `body_right` on the four posts. Turn a wheel shaft: everything must turn easily. Then glue the posts, the saddle and `head_right`. Join the horn with a bit of filament.
5. Press the wheels on, then stretch the rubber bands into their grooves.
6. Press the cranks on the leg shafts. The two pins of one shaft point opposite ways. The front right pin points up when the rear right one points down.
7. For each leg: `hip_peg` through the leg, then `hip_ring`, then glue the peg's tip into the body. The crank's pin sits in the leg's slot.
8. Press the two cams on the long shaft, thick sides the same way. Hang the wings on the saddle with 37 mm of filament each. They rest on the cams and fall back by themselves.

It rolls on its wheels; the hooves pass 1 mm over the floor, so use it on a hard, flat floor. Made by `Tools/ContentGen/wooden/print_unicorn.py`.
