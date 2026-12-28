#!/usr/bin/env python3
"""
Can the 18 weapons be told apart? Plays every swing and every hit of make_weapon_voices.py the way the game will, puts
it through a phone's small speaker, and compares each pair by how its loudness is spread over pitch (third-octave bands,
ear-weighted). Overall loudness is left out on purpose: it changes with every blow. Every pair must differ by 4 dB
(the average over the bands). It also names single random takes by the nearest average, as a listener would.
A computer comparing clean sounds is not an ear; the blind test on the listening page (make_weapon_page.py) decides.

Swings use weapon_swings.json: how each weapon's tip really moves in the game, 60 frames a second. Remake it after a
change to a swing:  dotnet run --project Tools/Verification/Tests -- --dump-swings Tools/ContentGen/audio/weapon_swings.json

Run:  python3 Tools/ContentGen/audio/compare_weapons.py
"""
import json
import pathlib

import numpy as np

import make_weapon_voices as V

SR = V.SR
FRAMES = json.loads((pathlib.Path(__file__).parent / "weapon_swings.json").read_text())
FAR_ENOUGH = 4.0  # dB
NAMES = {**{w: n for w, (n, _, _) in V.SWUNG.items()}, **V.THROWN, V.SPRAY: "Fire Extinguisher"}


# ------------------------------------------------------------------------------------------------ as the game plays it

def live(loops, gains, pitch, frame=1 / 60, start=0):
    """Loops whose volume and pitch are set once a frame. Unity glides the volume (5 ms here); the pitch steps."""
    n = int(SR * frame)
    at = start + np.cumsum(np.repeat(pitch, n)) - pitch[0]
    out = np.zeros(len(at))
    for x, gain in zip(loops, gains):
        g = np.convolve(np.pad(np.repeat(gain, n), (256, 0)), np.ones(256) / 256, "valid")[:len(at)]
        out += g * np.interp(at % len(x), np.arange(len(x) + 1), np.append(x, x[0]))
    return out


def full_speed(weapon):
    return max(f[0] for f in FRAMES[weapon]["full"] if f[1] == 1)


def swing(sounds, weapon, kind="full", seed=0, until_contact=False):
    """One swing: loudness, pitch and brightness from the tip's speed against this weapon's own full swing."""
    air = V.SWUNG[weapon][2]
    v, share, edge = np.array(FRAMES[weapon][kind]).T
    if until_contact:                   # the blow lands when it is fastest
        n = int(np.argmax(v * (share == 1))) + 1
        v, share, edge = v[:n], share[:n], edge[:n]
    of_full = v / full_speed(weapon)
    loud = of_full ** 2 / (of_full ** 2 + 0.55 ** 2) * share
    pitch = 0.55 + 0.45 * np.minimum(of_full, 1.15)
    led = 0.3 + 0.7 * edge if weapon in V.BLADES else 1.0
    mix = air.share * led * (0.7 + 0.3 * np.minimum(of_full, 1)) * np.pi / 2
    start = np.random.default_rng([7, seed]).integers(V.LOOP)
    return live((sounds[f"{weapon}_air_body"], sounds[f"{weapon}_air_bright"]), (loud * np.cos(mix), loud * np.sin(mix)), pitch, start=start)


def flight(sounds, weapon, speed, seconds, seed=0):
    """A thrown thing going past: by its speed against a full throw."""
    n = max(2, int(seconds * 60))
    of_full = speed / V.FLIGHT[weapon][2] * np.linspace(1, .9, n)
    start = np.random.default_rng([8, seed]).integers(V.LOOP)
    return live([sounds[f"{weapon}_flight"]], [of_full ** 2 / (of_full ** 2 + 0.55 ** 2)], 0.6 + 0.4 * of_full, start=start)


def spray(sounds, left, seed=0):
    """The hiss, a frame at a time, from how full the tank is (1 to 0): softer and lower as it empties."""
    left = np.asarray(left, float)
    start = np.random.default_rng([9, seed]).integers(V.LOOP)
    return live([sounds[f"{V.SPRAY}_hiss"]], [0.35 + 0.65 * left], 0.75 + 0.25 * left, start=start)


# ------------------------------------------------------------------------------------------------ as a phone plays it

EDGES = 200 * 2 ** (np.arange(19) / 3)  # third octaves, 200 Hz to 12.8 kHz


def bands(x):
    n = max(8192, len(x))
    f = np.fft.rfftfreq(n, 1 / SR)
    power = np.abs(np.fft.rfft(x, n)) ** 2 * V.ear(f) ** 2 / (1 + (350 / np.maximum(f, 1)) ** 6)  # a phone's speaker loses the bass
    return np.array([power[(f >= a) & (f < b)].sum() for a, b in zip(EDGES, EDGES[1:])])


def character(x, split=None):
    """The spread over pitch in dB, 35 dB deep; with 'split' (s) the start and the ring after it are kept apart."""
    parts = [bands(x)] if split is None else [bands(x[:int(split * SR)]), bands(x[int(split * SR):])]
    p = np.concatenate(parts)
    return 10 * np.log10(p / p.sum() + 10 ** -3.5)


def far(a, b):
    return float(np.sqrt(np.mean((a - b) ** 2)))


def compare(what, takes, split=None):
    """takes: weapon -> list of sounds. Returns the pairs, closest first."""
    each = {w: [character(x, split) for x in xs] for w, xs in takes.items()}
    average = {w: np.mean(c, 0) for w, c in each.items()}
    ids = list(takes)
    pairs = sorted((far(average[a], average[b]), a, b) for i, a in enumerate(ids) for b in ids[i + 1:])
    named = [min(ids, key=lambda q: far(c, average[q])) == w for w, cs in each.items() for c in cs]
    print(f"{what}: {len(ids)} things, {len(pairs)} pairs, one take named right {100 * np.mean(named):.0f}%. Closest:")
    for d, a, b in pairs[:5]:
        print(f"  {d:4.1f} dB  {NAMES[a]} / {NAMES[b]}")
    return pairs


def all_pairs(sounds):
    swings = {w: [swing(sounds, w, seed=s) for s in range(12)] for w in V.SWUNG}
    for w in V.THROWN:
        swings[w] = [np.concatenate([sounds[f"{w}_release"], flight(sounds, w, V.FLIGHT[w][2], .4, s)]) for s in range(12)]
    swings[V.SPRAY] = [spray(sounds, np.ones(40), s) for s in range(12)]
    hits = {w: [sounds[f"{w}_hit_{k}_{t}"] for k in ("medium", "heavy") for t in (1, 2, 3)] for w in V.SWUNG}
    hits.update({w: [sounds[f"{w}_land_{t}"] for t in (1, 2, 3)] for w in (*V.THROWN, V.SPRAY)})
    return compare("Swings, throws and spray", swings), compare("Hits and landings", hits, .05)


def main():
    sounds = V.make()
    V.check(sounds)
    for w in V.SWUNG:                   # phase 1's rule: harder is louder and higher
        tap, full = V.heard(swing(sounds, w, "tap")), V.heard(swing(sounds, w))
        assert full > tap * 1.4, f"{w}: a full swing is not clearly louder than a tap"
    near = [p for pairs in all_pairs(sounds) for p in pairs if p[0] < FAR_ENOUGH]
    if near:
        raise SystemExit("Too alike: " + ", ".join(f"{NAMES[a]} / {NAMES[b]} ({d:.1f} dB)" for d, a, b in near))
    print(f"Every pair differs by at least {FAR_ENOUGH:.0f} dB.")


if __name__ == "__main__":
    main()
