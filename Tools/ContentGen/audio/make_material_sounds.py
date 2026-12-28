#!/usr/bin/env python3
"""
The four materials the first recordings left out, so that every material in the game has a sound of its own:

    wet.*      fruit, melon and pumpkin: a dull skin, a squelch under it, and (a break) the rind cracking and drops falling
    sand.*     a dry thud and the grains running
    cloth.*    fabric and foam: a soft pat with air in it, no knock at all
    candy.*    hard sugar: dry little clicks, a crunch when it breaks

The knocks are Kenney's Impact Sounds (CC0), slowed, filtered and cut into grains; the squelch, the drops, the sand and the
air are made here (no free recording of them could be reached from the build machine). The rind's tear is Meta's Oculus
Audio Pack 1 (CC BY 4.0).

    python3 -I make_material_sounds.py --kenney DIR --meta DIR --out Assets/_Project/Audio/Recorded

Run it after build_sounds.py and make_wood_sounds.py; it brings sounds.json up to date. Needs numpy and ffmpeg. The same
every run: every random choice has a seed.
"""
import argparse
import json
import os
import sys
import zlib

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
from make_wood_sounds import SR, TEAR, band, fade, load, put, speed, unit, write  # noqa: E402

LAYERS = ("light", "medium", "heavy")
PEAK_DB = {"light": -9.0, "medium": -4.0, "heavy": -1.0, "any": -2.0}
QUIETER = {"wet": 2.0, "sand": 3.0, "cloth": 3.5, "candy": 0.0}   # dull sounds are dense: at the same peak they would drown a wood knock


def blank(seconds):
    return np.zeros(int(seconds * SR))


def air(rng, seconds, low, high, attack, tau):
    """Filtered noise that comes in over 'attack' and dies away with 'tau' (s)."""
    t = np.arange(int(seconds * SR)) / SR
    y = band(rng.normal(size=len(t)), low=low, high=high)
    return unit(y * np.minimum(1.0, t / max(1e-4, attack)) * np.exp(-t / tau))


def drop(rng, f0, tau):
    """A bubble closing in something wet: a short tone that rises (Minnaert's resonance)."""
    t = np.arange(int(tau * 6 * SR)) / SR
    f = f0 * (1.0 + 0.4 * (1.0 - np.exp(-t / (2 * tau))))
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / tau) * np.minimum(1.0, t / 0.001)


def squelch(rng, seconds, wetness):
    """Pulp being pressed: many small bubbles crowded together over a soft rush, opening from dark to bright."""
    out = blank(seconds)
    for _ in range(int(wetness * 90 * seconds) + 6):
        at = seconds * 0.75 * rng.random() ** 1.7
        put(out, drop(rng, rng.uniform(260, 1500), rng.uniform(0.003, 0.010)), at, rng.uniform(-16, -3) - 10 * at / seconds)
    put(out, air(rng, seconds, 250, 1300, 0.012, seconds * 0.22), 0.0, -5.0)
    put(out, air(rng, seconds, 1200, 5200, 0.03, seconds * 0.12), 0.004, -13.0)
    return unit(out)


def grains(rng, clips, seconds, count, pitch, level=(-20, -4), length=0.03, front=2.0, low=0.0):
    """Small knocks scattered over a time, thick at first."""
    out = blank(seconds + 0.1)
    for _ in range(count):
        x = clips[rng.integers(len(clips))][:int(length * 3 * SR)]
        x = fade(speed(x, rng.uniform(*pitch))[:int(length * SR)], end=length * 0.6)
        if low: x = band(x, low=low)
        at = seconds * rng.random() ** front
        put(out, unit(x), at, rng.uniform(*level) - 8 * at / seconds)
    return unit(out)


class Shelf:
    """The recordings these are cut from."""
    def __init__(self, kenney, meta):
        five = lambda name: [unit(load(kenney, f"{name}_{i:03d}")) for i in range(5)]
        self.soft, self.pat, self.punch = five("impact_soft_heavy"), five("impact_soft_medium"), five("impact_punch_medium")
        self.plank, self.knock, self.click = five("impact_plank_medium"), five("impact_wood_light"), five("impact_generic_light")
        self.plate, self.grit = five("impact_plate_light"), five("impact_mining")
        self.tear = unit(load(meta, TEAR))


def wet(s, rng, kind, layer, take):
    if kind == "debris":            # a bit of pulp lands: splat
        out = blank(0.24)
        put(out, band(speed(s.pat[take % 5], 1.25), high=1500), 0, -5)
        put(out, squelch(rng, 0.13, 1.0), 0.002, -1)
        return out
    k = LAYERS.index(layer)
    if kind == "hit":               # the skin holds: a hollow, wet thump
        out = blank((0.22, 0.32, 0.45)[k])
        put(out, band(speed(s.punch[take % 5], (1.1, 0.8, 0.6)[k]), high=(1500, 1000, 800)[k]), 0, (-3, -1, 0)[k])
        put(out, band(speed(s.knock[take % 5], (1.0, 0.75, 0.6)[k]), high=2600), 0, (-9, -10, -11)[k])
        put(out, squelch(rng, (0.08, 0.16, 0.28)[k], (0.5, 0.8, 1.1)[k]), 0.006, (-9, -7, -8)[k])
        return out
    out = blank((0.42, 0.8, 1.25)[k])   # it gives way
    put(out, speed(s.plank[take % 5], (1.0, 0.72, 0.55)[k]), 0, (-3, -3, -2)[k])
    put(out, band(speed(s.punch[(take + 1) % 5], (1.0, 0.65, 0.5)[k]), high=900), 0, (-9, -2, 2)[k])
    rind = band(speed(s.tear[int(0.02 * SR):], rng.uniform(0.45, 0.6)), low=300, high=3800)[:int((0.1, 0.2, 0.3)[k] * SR)]
    put(out, fade(unit(rind), end=0.06), 0.006, (-10, -9, -8)[k])
    put(out, squelch(rng, (0.22, 0.42, 0.65)[k], (0.8, 1.2, 1.6)[k]), 0.015, (-7, -4, -3)[k])
    for _ in range((3, 9, 20)[k]):  # what was inside, coming down
        at = rng.uniform(0.18, (0.34, 0.68, 1.1)[k])
        put(out, drop(rng, rng.uniform(420, 1700), rng.uniform(0.003, 0.008)), at, rng.uniform(-26, -15))
        put(out, band(speed(s.pat[rng.integers(5)], rng.uniform(1.2, 1.8)), high=2500), at, rng.uniform(-20, -12))
    return out


def sand(s, rng, kind, layer, take):
    k = 0 if kind == "debris" else LAYERS.index(layer)
    length = (0.16, 0.3, 0.5)[k]
    out = blank(length + 0.12)
    if kind == "hit": put(out, band(speed(s.soft[take % 5], (1.0, 0.75, 0.6)[k]), high=(900, 520, 380)[k]), 0, (-5, 0, 0)[k])
    put(out, air(rng, length, 1400, 7000, 0.004, length * 0.3), 0, (-3, -9, -11)[k])
    put(out, grains(rng, s.grit, length, (35, 90, 170)[k], (2.2, 3.2), length=0.012, low=1500), 0, (-2, -8, -10)[k])
    return out


def cloth(s, rng, kind, layer, take):
    k = 0 if kind == "debris" else LAYERS.index(layer)
    out = blank((0.18, 0.26, 0.36)[k])
    put(out, band(speed(s.pat[take % 5] if k == 0 else s.soft[take % 5], (1.05, 0.8, 0.62)[k]), high=(800, 480, 330)[k]), 0, 0)
    put(out, air(rng, (0.12, 0.2, 0.3)[k], 350, (2600, 2200, 1900)[k], 0.012, (0.035, 0.05, 0.07)[k]), 0.002, (-8, -11, -13)[k])
    if kind == "debris": out = band(out, low=140)
    return out


def candy(s, rng, kind, layer, take):
    both = s.click + s.plate
    if kind == "debris":            # one sweet: a click, and it bounces
        out = blank(0.2)
        for at, level in ((0, 0), (rng.uniform(0.05, 0.075), -8), (rng.uniform(0.1, 0.13), -15)):
            put(out, fade(speed(both[(take * 3) % 10], rng.uniform(1.7, 2.1))[:int(0.05 * SR)], end=0.03), at, level)
        return out
    k = LAYERS.index(layer)
    if kind == "hit":               # a hard knock with a rattle in it
        out = blank((0.16, 0.26, 0.36)[k])
        put(out, speed(s.click[take % 5], (1.7, 1.25, 0.95)[k]), 0, -1)
        put(out, band(speed(s.knock[take % 5], (1.3, 0.9, 0.7)[k]), high=2200), 0, (-10, -5, -2)[k])
        put(out, grains(rng, both, (0.08, 0.16, 0.24)[k], (3, 9, 18)[k], (1.6, 2.4), low=1200), 0.008, (-9, -9, -10)[k])
        return out
    out = blank((0.3, 0.55, 0.85)[k])   # crunch: it snaps, then rains
    put(out, speed(s.plate[take % 5], (1.6, 1.1, 0.85)[k]), 0, -3)
    put(out, band(speed(s.knock[take % 5], (1.1, 0.75, 0.55)[k]), high=1500), 0, (-8, -3, 0)[k])
    put(out, grains(rng, both, (0.05, 0.08, 0.12)[k], (12, 30, 60)[k], (1.3, 2.6), length=0.012), 0, (-3, -4, -5)[k])
    put(out, grains(rng, both, (0.2, 0.42, 0.7)[k], (8, 22, 45)[k], (1.6, 2.5), front=1.2, low=1200), 0.03, (-9, -9, -10)[k])
    return out


MAKE = {"wet": wet, "sand": sand, "cloth": cloth, "candy": candy}
TAKES = {("wet", "hit"): 4, ("wet", "break"): 4, ("wet", "debris"): 5, ("sand", "hit"): 3, ("sand", "debris"): 4,
         ("cloth", "hit"): 3, ("cloth", "debris"): 4, ("candy", "hit"): 3, ("candy", "break"): 3, ("candy", "debris"): 5}


def make(kenney, meta):
    shelf, sounds = Shelf(kenney, meta), {}
    for (family, kind), takes in TAKES.items():
        for layer in ("any",) if kind == "debris" else LAYERS:
            name = f"{family}.{kind}"
            sounds[(name, layer)] = [np.tanh(1.4 * unit(MAKE[family](shelf, np.random.default_rng(zlib.crc32(f"{name}.{layer}.{t}".encode())), kind, layer, t)))
                                     for t in range(takes)]
    return sounds


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--kenney", required=True)
    ap.add_argument("--meta", required=True)
    ap.add_argument("--out", required=True)
    args = ap.parse_args()
    listing = os.path.join(args.out, "sounds.json")
    with open(listing, encoding="utf-8") as f: book = json.load(f)
    credit = {x["id"]: f"{x['name']} by {x['author']}" for x in book["sources"]}
    total = 0.0
    for (id_, layer), takes in make(args.kenney, args.meta).items():
        files = [f"{id_.replace('.', '_')}_{layer}_{i + 1:02d}.wav" for i in range(len(takes))]
        for name, y in zip(files, takes): total += write(os.path.join(args.out, name), y, PEAK_DB[layer] - QUIETER[id_.split(".")[0]])
        sources = ["kenney", "meta"] if id_ == "wet.break" else ["kenney"]
        entry = {"id": id_, "layer": layer, "kind": "oneshot", "stereo": False, "files": files, "source": ",".join(sources),
                 "licence": "CC-BY-4.0" if "meta" in sources else "CC0-1.0", "credit": "; ".join(credit[x] for x in sources)}
        at = next((i for i, x in enumerate(book["sounds"]) if x["id"] == id_ and x["layer"] == layer), None)
        if at is None: book["sounds"].append(entry)
        else: book["sounds"][at] = entry
    with open(listing, "w", encoding="utf-8", newline="\n") as f:
        json.dump(book, f, indent=1)
        f.write("\n")
    print(f"{total:.1f} s of fruit, sand, cloth and candy, {total * SR * 2 / 3.6e6:.2f} MB as ADPCM")


if __name__ == "__main__":
    main()
