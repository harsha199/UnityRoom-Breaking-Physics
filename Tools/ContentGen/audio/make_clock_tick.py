#!/usr/bin/env python3
"""
The grandfather clock's tick and tock, synthesized with make_sfx.py's building blocks into Assets/_Project/Audio/Generated:
  Clock_Tick_01-02  a steel pallet stops a brass wheel: a small click, and the wooden case answers; the tock is a little lower
No recording in it, so there is nothing to credit.

Run:  python3 Tools/ContentGen/audio/make_clock_tick.py      (the output is the same every time)
"""
import pathlib
import sys

import numpy as np

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1]))
import make_sfx as S  # noqa: E402


def tick(rng, pitch):
    return S.mix(0.16, [(S.burst(rng, 0.02, 0.0016, 1500, 6000), 0.0, 0.7),
                        (S.modes(rng, 2100 * pitch, [1.0, 1.83, 2.71], [0.008, 0.005, 0.003], [0.5, 0.3, 0.15], 0.06), 0.0, 0.8),
                        (S.modes(rng, 290 * pitch, [1.0, 1.62, 2.4], [0.030, 0.020, 0.012], [1.0, 0.5, 0.3], 0.15), 0.001, 0.7)])


def main():
    for v, pitch in enumerate((1.0, 0.84)):
        S.write(f"Clock_Tick_{v + 1:02d}", S.finish(tick(np.random.default_rng(44000 + v), pitch)))
    print("wrote 2 clock sounds to", S.OUT)


if __name__ == "__main__":
    main()
