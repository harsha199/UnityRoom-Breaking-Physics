#!/usr/bin/env python3
"""
4.3: the pool's sounds, synthesized with make_sfx.py's building blocks into Assets/_Project/Audio/Generated:
  Water_Splash_01-03  something hits the water: a wash of filtered noise and a handful of bubbles
  Water_Plop_01-03    a small thing drops in: one bubble's rising chirp (a Minnaert resonance)
  Water_Step_01-03    a foot through 20 cm of water: a soft low slosh
No recorded CC0 water set was reachable from the build machine; these stand in, and real ones drop into the same names.

Run:  python3 Tools/ContentGen/audio/make_water_sfx.py      (the output is the same every time)
"""
import pathlib
import sys

import numpy as np

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1]))
import make_sfx as S  # noqa: E402


def bubble(rng, duration, f0, rise, tau):
    """A bubble rings at a pitch set by its size and rises as it nears the surface."""
    t = S.times(duration)
    f = f0 * (1.0 + rise * (1.0 - np.exp(-t / (tau * 2))))
    phase = 2 * np.pi * np.cumsum(f) / S.SR
    return np.sin(phase) * S.decay(duration, tau, attack=0.002)


def splash(rng):
    total = 0.9
    wash = S.noise(rng, total, 300, 5000) * S.decay(total, S.uni(rng, 0.12, 0.2), attack=0.004)
    parts = [(wash, 0.0, 1.0), (S.burst(rng, 0.08, 0.02, 120, 900), 0.0, 0.8)]
    for _ in range(int(S.uni(rng, 6, 11))):
        parts.append((bubble(rng, 0.2, S.uni(rng, 350, 1100), S.uni(rng, 0.3, 0.9), S.uni(rng, 0.02, 0.05)),
                      S.uni(rng, 0.02, 0.45), S.uni(rng, 0.15, 0.4)))
    return S.mix(total, parts)


def plop(rng):
    total = 0.35
    return S.mix(total, [(bubble(rng, 0.3, S.uni(rng, 500, 900), S.uni(rng, 0.6, 1.2), S.uni(rng, 0.03, 0.06)), 0.0, 1.0),
                         (S.burst(rng, 0.03, 0.006, 800, 4000), 0.0, 0.25)])


def step(rng):
    total = 0.5
    slosh = S.noise(rng, total, 120, 1400) * S.decay(total, S.uni(rng, 0.08, 0.14), attack=0.03)
    return S.mix(total, [(slosh, 0.0, 1.0),
                         (bubble(rng, 0.15, S.uni(rng, 250, 450), 0.4, 0.03), S.uni(rng, 0.03, 0.12), 0.25)])


RECIPES = [("Water_Splash", splash, 3), ("Water_Plop", plop, 3), ("Water_Step", step, 3)]


def main():
    for index, (name, recipe, variants) in enumerate(RECIPES):
        for v in range(variants):
            rng = np.random.default_rng(43000 + 100 * index + v)
            S.write(f"{name}_{v + 1:02d}", S.finish(recipe(rng)))
    print("wrote", sum(r[2] for r in RECIPES), "water sounds to", S.OUT)


if __name__ == "__main__":
    main()
