#!/usr/bin/env python3
"""
The air a swung weapon cuts, as two seamless loops, synthesized with make_sfx.py's building blocks into
Assets/_Project/Audio/Generated (no third-party audio):
  Swing_Air_Low_01    the body of the whoosh: a broad band of noise around 330 Hz, high enough for a phone's speaker
  Swing_Air_Edge_01   the bright part: noise around 2.6 kHz, what a fast tip or a blade led by its edge adds

SwingVoice sets their loudness and pitch every frame from how the weapon moves, so nothing here has a beginning, a
peak or an end. The noise is filtered in the frequency domain, which wraps round: the last sample runs into the first.
The length is a whole number of ADPCM blocks (64 samples), so the compressed loop has no gap either.

Run:  python Tools/ContentGen/audio/make_swing_loops.py      (the output is the same every time)
"""
import pathlib
import sys

import numpy as np

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1]))
import make_sfx as S  # noqa: E402

SAMPLES = 64 * 1378  # 88,192 samples: 2.0 s


def loop(seed, low, high, order):
    rng = np.random.default_rng(seed)
    x = S.band(rng.standard_normal(SAMPLES), low, high, order)
    x = x / (3.0 * np.std(x))         # even loudness: only the rare spikes go past 1...
    x = np.tanh(x) / np.tanh(1.0)     # ...and those are rounded off
    return 0.89 * x / np.max(np.abs(x))


def main():
    for name, x in (("Swing_Air_Low_01", loop(61000, 180, 600, 2)), ("Swing_Air_Edge_01", loop(61001, 1500, 4500, 1))):
        seam, inside = abs(x[0] - x[-1]), np.max(np.abs(np.diff(x)))
        assert seam <= inside, f"{name}: the loop clicks ({seam:.3f} at the seam, {inside:.3f} at most inside)"
        S.write(name, x)
        print(f"{name}: {len(x) / S.SR:.2f} s, level {20 * np.log10(np.std(x)):.1f} dB, seam {seam:.4f} (largest step inside {inside:.4f})")


if __name__ == "__main__":
    main()
