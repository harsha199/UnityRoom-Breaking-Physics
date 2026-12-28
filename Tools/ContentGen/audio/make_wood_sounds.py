#!/usr/bin/env python3
"""
What wood sounds like under a blade, and when it gives way. Cut from real recordings, nothing synthesised:

    weapon.chop     an axe biting into a log: six different blows of one real session of chopping
    weapon.nick     a lighter blade (machete, saber, katana, knife) in wood: five of the lighter blows of the session
    wood.break      wood giving way. light: a crack opens. medium: a piece splits off. heavy: it breaks right through.
                    Each is a crack, the fibres tearing one after another, and (medium, heavy) the pieces dropping.

The chopping is WEAPAxe_WoodCutAxe_OS_01 of Meta's Oculus Audio Pack 1 (CC BY 4.0): its loudest snaps, slowed down, are
the crack of the split, and thin slices of it are the fibres. PAPRRip_PaperTear and WOODImpt_LargeWoodDrop of the same pack
are the tearing and the pieces, with planks from Kenney's Impact Sounds (CC0).

    python3 -I make_wood_sounds.py --kenney DIR --meta DIR --out Assets/_Project/Audio/Recorded

Run it after build_sounds.py, whose older versions of these files it replaces (same names, so every reference holds), and
it brings sounds.json up to date. Needs numpy and ffmpeg. The same every run: every random choice has a seed.
"""
import argparse
import json
import os
import subprocess
import sys
import wave

import numpy as np

SR = 44100
AXE, TEAR, DROP = "WEAPAxe_WoodCutAxe_OS_01", "PAPRRip_PaperTear_OS_01", "WOODImpt_LargeWoodDrop_OS_01"

# Where each blow of the session starts (s). The deep ones ring the log; the light ones are mostly the bite.
DEEP = [1.85, 5.04, 3.20, 15.38, 9.62, 0.52]
LIGHT = [3.68, 10.98, 1.40, 12.28, 8.21]
SNAPS = [6.41, 10.13, 15.77, 10.98]      # the sharpest: slowed down, wood letting go
BODIES = [9.62, 1.85, 17.91, 3.20]       # the ones with the most of the log in them
GRAINS = [6.41, 10.13, 11.38, 15.77, 16.10, 7.80, 0.07, 14.16]

PEAK_DB = {"weapon.chop": -1.0, "weapon.nick": -3.0, "light": -9.0, "medium": -4.0, "heavy": -1.0}


def db(x):
    return 10.0 ** (x / 20.0)


def load(root, name):
    for where, _, files in os.walk(root):
        if name + ".ogg" in files:
            raw = subprocess.run(["ffmpeg", "-v", "error", "-i", os.path.join(where, name + ".ogg"), "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"],
                                 check=True, capture_output=True).stdout
            return np.frombuffer(raw, np.float32).astype(float)
    sys.exit(f"missing source file {name}.ogg in {root}")


def band(y, low=0.0, high=0.0):
    """Keeps what is above 'low' and below 'high' Hz, with gentle slopes."""
    n = len(y) + SR // 10
    f = np.fft.rfftfreq(n, 1.0 / SR)
    gain = np.ones_like(f)
    if low: gain /= np.sqrt(1.0 + (low / np.maximum(f, 1.0)) ** 6)
    if high: gain /= np.sqrt(1.0 + (f / high) ** 6)
    return np.fft.irfft(np.fft.rfft(y, n) * gain, n)[:len(y)]


def speed(y, ratio):
    """Plays it 'ratio' times as fast, pitch and all."""
    if ratio < 1.0: at = np.arange(0, len(y) - 1, ratio)
    else:
        y = band(y, high=0.45 * SR / ratio)
        at = np.arange(0, len(y) - 1, ratio)
    return np.interp(at, np.arange(len(y)), y)


def fade(y, start=0.0005, end=0.03):
    y = y.copy()
    a, b = min(len(y), max(1, int(start * SR))), min(len(y), int(end * SR))
    y[:a] *= np.linspace(0, 1, a)
    y[-b:] *= np.linspace(1, 0, b) ** 2
    return y


def unit(y):
    return y / max(1e-9, np.abs(y).max())


def put(into, y, at, level):
    k = int(at * SR)
    if k >= len(into): return
    y = y[:len(into) - k]
    into[k:k + len(y)] += y * db(level)


class Session:
    """The chopping session, one blow at a time."""
    def __init__(self, y):
        self.y = y
        hop = SR // 400
        loud = np.array([np.sqrt((y[k:k + hop] ** 2).mean()) for k in range(0, len(y) - hop, hop)])
        starts, k = [], 8
        while k < len(loud):
            if loud[k] > 0.03 and loud[k] > 3.0 * loud[max(0, k - 8):k - 1].mean():
                starts.append(k * hop)
                k += 20
            else: k += 1
        self.starts = np.array(starts)

    def blow(self, at, longest=0.45):
        i = int(np.abs(self.starts - at * SR).argmin())
        if abs(self.starts[i] - at * SR) > 0.03 * SR: sys.exit(f"no blow at {at} s: is this the right recording?")
        begin = self.starts[i]
        end = self.starts[i + 1] if i + 1 < len(self.starts) else len(self.y)
        piece = self.y[max(0, begin - SR // 100):min(end - SR // 50, begin + int(longest * SR))]
        first = int(np.argmax(np.abs(piece) > 0.03 * np.abs(piece).max()))
        return unit(fade(piece[max(0, first - SR // 1000):], end=0.08))


def chop(s, at, body):
    """One blow as it was recorded; the wood's own low end brought up a little, and the needle-sharp peak rounded so it sounds as loud as it is."""
    y = s.blow(at)
    y = y + body * band(y, high=350.0)
    return np.tanh(1.8 * unit(y))


def nick(s, at):
    y = s.blow(at, 0.32)
    return np.tanh(1.5 * unit(y - 0.5 * band(y, high=300.0)))


def fibres(s, rng, count, seconds, low=500.0):
    """Fibres letting go one after another: thin slices of real blows, thick and fast at first, then the last stragglers in little runs."""
    out = np.zeros(int((seconds + 0.1) * SR))
    runs = max(2, count // 9)
    centres = np.sort(rng.random(runs) ** 1.5) * seconds
    centres[0] = 0.0
    for k in range(count):
        at = centres[rng.integers(runs)] + abs(rng.normal(0.0, 0.035))
        if at >= seconds: continue
        slice_ = s.blow(GRAINS[rng.integers(len(GRAINS))])[:int(rng.uniform(0.006, 0.030) * SR)]
        slice_ = band(speed(fade(slice_, end=0.006), rng.uniform(0.7, 1.7)), low=low)
        put(out, unit(slice_), at, rng.uniform(-14.0, -2.0) - 9.0 * at / seconds)
    return out


def tearing(tear, rng, seconds):
    """A long rasp under the fibres: a tear slowed to half, as thick wood is to paper."""
    y = band(speed(tear, rng.uniform(0.42, 0.52)), low=350.0, high=4200.0)
    y = unit(y[:int(seconds * SR)])
    return y * np.linspace(1.0, 0.15, len(y))


def give(s, tear, drop, planks, layer, take):
    rng = np.random.default_rng(1000 * ["light", "medium", "heavy"].index(layer) + take)
    snap, body = s.blow(SNAPS[take % 4]), s.blow(BODIES[take % 4])
    if layer == "light":        # a crack runs in and stops: dry ticks, nothing falls
        out = np.zeros(int(0.45 * SR))
        put(out, speed(snap, 0.85 + 0.05 * take), 0.0, -3.0)
        put(out, fibres(s, rng, 14, 0.28, 700.0), 0.012, -4.0)
        return fade(out, end=0.1)
    if layer == "medium":       # a piece splits off along the grain
        out = np.zeros(int(1.0 * SR))
        put(out, speed(snap, 0.62 + 0.04 * take), 0.0, 0.0)
        put(out, band(speed(body, 0.75), high=1500.0), 0.0, -4.0)
        put(out, fibres(s, rng, 30, 0.38), 0.01, -3.0)
        put(out, tearing(tear, rng, 0.35), 0.015, -13.0)
        put(out, speed(planks[take % len(planks)], 1.15), 0.42 + 0.05 * rng.random(), -13.0)
        put(out, speed(planks[(take + 2) % len(planks)], 1.35), 0.60 + 0.06 * rng.random(), -18.0)
        return fade(out, end=0.2)
    out = np.zeros(int(1.55 * SR))   # right through: the big crack, a second as the last of it goes, the halves landing
    put(out, speed(snap, 0.45 + 0.03 * take), 0.0, 0.0)
    put(out, speed(s.blow(SNAPS[(take + 1) % 4]), 0.8), 0.004, -5.0)
    put(out, band(speed(body, 0.55), high=900.0), 0.0, -1.0)
    put(out, fibres(s, rng, 55, 0.62, 380.0), 0.012, -1.5)
    put(out, tearing(tear, rng, 0.6), 0.02, -10.0)
    second = 0.17 + 0.07 * rng.random()
    put(out, speed(s.blow(SNAPS[(take + 2) % 4]), 0.6), second, -6.0)
    put(out, unit(speed(drop, 0.85 + 0.06 * take)), 0.55 + 0.08 * rng.random(), -9.0)
    put(out, speed(planks[take % len(planks)], 0.9), 0.80 + 0.1 * rng.random(), -14.0)
    return fade(np.tanh(1.3 * unit(out)), end=0.3)


def write(path, y, peak):
    y = unit(y) * db(peak)
    quiet = np.nonzero(np.abs(y) > db(peak - 60.0))[0]
    y = fade(y[:min(len(y), quiet[-1] + SR // 50)], end=0.02)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(np.round(y * 32767).astype("<i2").tobytes())
    return len(y) / SR


def make(meta, kenney):
    s = Session(load(meta, AXE))
    tear, drop = unit(load(meta, TEAR)), unit(load(meta, DROP))
    planks = [unit(load(kenney, f"impact_plank_medium_{i:03d}")) for i in range(5)]
    sounds = {("weapon.chop", "any"): [chop(s, at, 0.6) for at in DEEP], ("weapon.nick", "any"): [nick(s, at) for at in LIGHT]}
    for layer in ("light", "medium", "heavy"):
        sounds[("wood.break", layer)] = [give(s, tear, drop, planks, layer, take) for take in range(4)]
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
    for (id_, layer), takes in make(args.meta, args.kenney).items():
        files = [f"{id_.replace('.', '_')}_{layer}_{i + 1:02d}.wav" for i in range(len(takes))]
        for name, y in zip(files, takes): total += write(os.path.join(args.out, name), y, PEAK_DB.get(layer, PEAK_DB.get(id_)))
        sources = ["kenney", "meta"] if id_ == "wood.break" and layer != "light" else ["meta"]
        entry = {"id": id_, "layer": layer, "kind": "oneshot", "stereo": False, "files": files, "source": ",".join(sources),
                 "licence": "CC-BY-4.0", "credit": "; ".join(credit[x] for x in sources)}
        at = next((i for i, x in enumerate(book["sounds"]) if x["id"] == id_ and x["layer"] == layer), None)
        if at is None: book["sounds"].append(entry)
        else: book["sounds"][at] = entry
    with open(listing, "w", encoding="utf-8", newline="\n") as f:
        json.dump(book, f, indent=1)
        f.write("\n")
    print(f"{total:.1f} s of wood")


if __name__ == "__main__":
    main()
